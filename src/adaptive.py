from dataclasses import dataclass
import math
@dataclass(frozen=True)
class Polling:
    mode: str
    speed_seconds: int | None
    devices_seconds: int | None

def choose_polling(cpu: float, ram: float, *, visible: bool, gaming: bool = False) -> Polling:
    if not visible:
        return Polling("closed", None, None)
    if any(type(x) not in (int,float) or not math.isfinite(x) or not 0 <= x <= 100 for x in (cpu,ram)):
        return Polling("unknown", None, None)
    if cpu >= 85 or ram >= 90:
        return Polling("overload", None, None)
    if cpu >= 65 or ram >= 80:
        return Polling("minimal", 10, 60)
    if gaming or cpu >= 40:
        return Polling("economy", 3, 20)
    return Polling("normal", 1, 10)
