// GPL-3.0-only. Per-session feedback, written on the control thread.
#pragma once
#include <algorithm>
#include <atomic>
#include <chrono>
#include <memory>

struct YaoyingRate {
  using Clock = std::chrono::steady_clock;
  const int ceiling, floor;
  std::atomic<int> target;
  std::atomic<int> applied{0};
  void start(int hint) {
    target.store(std::clamp(hint > 0 ? hint : 8000, floor, ceiling));
  }
  Clock::time_point next;
  int baseline = 0, slow = 0, clean = 0, damage = 0;
  YaoyingRate(int top, int bottom, Clock::time_point now):
    ceiling(top), floor(std::min(top,bottom)), target(top), next(now+std::chrono::seconds(3)) {}

  void sample(int ms, Clock::time_point now) {
    if (now < next) return;
    next = now + std::chrono::seconds(1);
    if (ms <= 0) { clean = 0; return; }
    if (!baseline || ms < baseline) baseline = ms;
    bool loss = damage >= 2;
    bool high = ms > baseline + std::max(35, baseline/3) || ms >= 250;
    slow = high ? slow+1 : 0;
    clean = !damage && ms < baseline+18 && ms < 180 ? clean+1 : 0;
    damage = 0;
    int rate = target.load();
    if (loss || slow >= 2) {
      target.store(std::max(floor, rate/10 * (ms >= 350 || loss ? 6 : 8)));
      slow = clean = 0;
      next += std::chrono::seconds(2);
    } else if (clean >= 6) {
      target.store(std::min(ceiling, rate+std::max(500,rate/5)));
      clean = 0;
    }
  }
};
