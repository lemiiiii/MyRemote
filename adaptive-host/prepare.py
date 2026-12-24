"""Apply only to the pinned Sunshine source. GPL-3.0-only."""
import shutil
from pathlib import Path
import sys

print("Preparing adaptive host", flush=True)
root = Path(sys.argv[1]) / "src"
shutil.copyfile(Path(__file__).with_name("yaoying_rate.h"), root / "yaoying_rate.h")
def patch(file, old, new):
    print(file, flush=True)
    p = root / file
    text = p.read_text(encoding="utf-8")
    if text.count(old) != 1:
        raise ValueError((file,old,text.count(old)))
    p.write_text(text.replace(old,new), encoding="utf-8")

patch('config.h', 'double minimum_fps_target;', 'int yaoying_floor_kbps = 0;\n    double minimum_fps_target;')
patch('config.cpp','0  // minimum_fps_target','0, // yaoying_floor_kbps\n    0  // minimum_fps_target')
k='double_between_f(vars, "minimum_fps_target"'
patch('config.cpp', k,'int_between_f(vars, "yaoying_floor_kbps", video.yaoying_floor_kbps, {0, 500000});\n    '+k)
patch('video.h','#include <chrono>', '#include <chrono>\n#include "yaoying_rate.h"')
k='int enableIntraRefresh;'
patch('video.h',k,'int enableIntraRefresh;\n    std::shared_ptr<YaoyingRate> yaoying {}; // adaptive session\n    ')
k='session->config = config;'
patch('stream.cpp', k, k+'''
      auto &monitor = session->config.monitor;
      if (::config::video.yaoying_floor_kbps > 0 && monitor.bitrate > 0 && monitor.bitrate <= 500000) {
        monitor.yaoying = std::make_shared<YaoyingRate>(monitor.bitrate, std::max(500, ::config::video.yaoying_floor_kbps), YaoyingRate::Clock::now());
      }''')
k='net::packet_t packet {event.packet};'
patch('stream.cpp',k,k+'''
            if (auto &adaptive = session->config.monitor.yaoying; adaptive) {
              auto now = YaoyingRate::Clock::now();
              if (now >= adaptive->next) {
                yy_exchange(session->control.expected_peer_address, *adaptive, false);
                enet_peer_ping(event.peer);
                adaptive->sample(static_cast<int>(event.peer->roundTripTime), now);
              }
            }''')
for typ in ('REQUEST_IDR_FRAME','INVALIDATE_REF_FRAMES'):
    k='server->map(packetTypes[IDX_'+typ+'], [&](session_t *session, const std::string_view &payload) {'
    patch('stream.cpp',k,k+'''
      if (auto &adaptive = session->config.monitor.yaoying; adaptive && adaptive->damage < 2) ++adaptive->damage;''')
patch('nvenc/nvenc_base.h','void *encoder = nullptr;', '''std::shared_ptr<YaoyingRate> yy_rate;
    NV_ENC_INITIALIZE_PARAMS yy_init {};
    NV_ENC_CONFIG yy_config {};
    void *encoder = nullptr;''')
k='log_created_encoder(init_params, enc_config, config, client_config, buffer_format);'
patch('nvenc/nvenc_base.cpp',k,k+'''
    yy_rate.reset();
    if (client_config.yaoying && nvenc->nvEncReconfigureEncoder &&
        get_encoder_cap(init_params.encodeGUID, NV_ENC_CAPS_SUPPORT_DYN_BITRATE_CHANGE) > 0) {
      yy_init = init_params;
      yy_config = enc_config;
      yy_init.encodeConfig = &yy_config;
      yy_rate = client_config.yaoying;
      yy_rate->applied.store(static_cast<int>(enc_config.rcParams.averageBitRate/1000u));
      BOOST_LOG(info) << "Yaoying adaptive NVENC ready, ceiling Kbps " << yy_rate->ceiling;
    }''')
k='assert(registered_input_buffer);\n    assert(output_bitstream);'
patch('nvenc/nvenc_base.cpp',k,k+'''
    // Only the encoding thread touches the driver. No codec reset or new IDR.
    if (yy_rate) {
      const auto bps = static_cast<uint32_t>(yy_rate->target.load()) * 1000u;
      if (bps != yy_config.rcParams.averageBitRate) {
        NV_ENC_CONFIG proposed = yy_config;
        proposed.rcParams.averageBitRate = bps;
        NV_ENC_RECONFIGURE_PARAMS change {};
        change.version = NV_ENC_RECONFIGURE_PARAMS_VER;
        change.reInitEncodeParams = yy_init;
        change.reInitEncodeParams.encodeConfig = &proposed;
        const auto rc = nvenc->nvEncReconfigureEncoder(encoder, &change);
        if (rc == NV_ENC_SUCCESS) {
          yy_config = proposed;
          yy_rate->applied.store(static_cast<int>(bps/1000u));
          BOOST_LOG(info) << "Yaoying NVENC applied Kbps " << bps/1000u;
        } else {
          BOOST_LOG(warning) << "Yaoying NVENC fixed rate fallback " << static_cast<int>(rc);
          yy_rate->applied.store(0);
          yy_rate.reset();
        }
      }
    }''')

# Exercise a bitrate change on the existing HEVC dummy-frame validation path.
k = 'int validate_config(std::shared_ptr<platf::display_t> disp, const encoder_t &encoder, const config_t &config) {'
patch('video.cpp', k, k.replace('&config)', '&source_config)')+'''
    auto config = source_config;
    if (::config::video.yaoying_floor_kbps > 0 && encoder.name == "nvenc" &&
        config.videoFormat == 1 && config.dynamicRange == 0 && config.chromaSamplingType == 0 && config.bitrate == 1000) {
      config.yaoying = std::make_shared<YaoyingRate>(1000, 800, YaoyingRate::Clock::now());
      config.yaoying->target.store(800);
      BOOST_LOG(info) << "Yaoying HEVC dummy frame probe 1000 -> 800 Kbps";
    }''')

# Local per-peer numeric mailbox. No file paths, commands or new network sockets.
patch("stream.cpp", "namespace stream {", """static void yy_exchange(const std::string &, YaoyingRate &, bool);
namespace stream {""")
k = "session.control.expected_peer_address = addr_string;"
patch("stream.cpp", k, k+"""
      if (auto &adaptive = session.config.monitor.yaoying; adaptive) {
        yy_exchange(addr_string, *adaptive, true);
        BOOST_LOG(info) << "Yaoying start / ceiling Kbps " << adaptive->target.load() << " / " << adaptive->ceiling;
      }""")
with (root / "stream.cpp").open("a",encoding="utf-8") as f:
    f.write(r"""
#ifdef _WIN32
#include <windows.h>
#endif
static void yy_exchange(const std::string &address, YaoyingRate &rate, bool startup) {
  if (startup) rate.start(0);
#ifdef _WIN32
  const auto ip = address.starts_with("::ffff:") ? address.substr(7) : address;
  if (!ip.starts_with("100.") || ip.size()>15 || ip.find_first_not_of("0123456789.")!=std::string::npos) return;
  const auto name = std::string("Local\\YaoyingRateV2-") + ip;
  const auto h = OpenFileMappingA(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, name.c_str());
  if (!h) return;
  auto data = static_cast<volatile LONG *>(MapViewOfFile(h, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, 32));
  if (data) {
    auto now = GetTickCount();
    if (startup) {
      auto stamp = static_cast<DWORD>(InterlockedExchange(data+1,0));
      auto hint = InterlockedExchange(data,0);
      if (stamp && now-stamp < 60000 && hint>=1000 && hint<=500000) rate.start(static_cast<int>(hint));
      InterlockedExchange(data+4,0);
    } else {
      InterlockedExchange(data+2,rate.applied.load());
      InterlockedExchange(data+3,rate.ceiling);
      InterlockedExchange(data+4,static_cast<LONG>(now));
    }
    UnmapViewOfFile(const_cast<LONG *>(data));
  }
  CloseHandle(h);
#endif
}
""")
