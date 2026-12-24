#include "yaoying_rate.h"
#include <cassert>
int main() {
  auto now=YaoyingRate::Clock::now();
  YaoyingRate r(8000,1000,now);
  auto tick=[&](int ms){now+=std::chrono::seconds(1);r.sample(ms,now);};
  for(int i=0;i<6;++i)tick(10);
  tick(300);tick(10);assert(r.target==8000);
  tick(110);tick(115);assert(r.target==6400);
  for(int i=0;i<40;++i)tick(900);
  assert(r.target==1000);
  for(int i=0;i<300;++i)tick(10);
  assert(r.target==8000);
  r.damage=2;tick(10);assert(r.target==4800);
  YaoyingRate wide(18458,1000,now);
  wide.start(0);
  assert(wide.target==8000);
  for(int i=0;i<60;++i){now+=std::chrono::seconds(1);wide.sample(10,now);}
  assert(wide.target==18458);
  wide.start(42000);
  assert(wide.target==18458);
  wide.start(1);
  assert(wide.target==1000);
  wide.start(2300);
  assert(wide.target==2300);
  YaoyingRate s(900,2000,now);
  assert(s.floor==900);
}
