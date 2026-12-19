"""Local UI preferences only; never writes router configuration."""
from dataclasses import dataclass
@dataclass(frozen=True)
class Settings:
    palette: str = "aura"
    theme: str = "system"
    def __post_init__(self):
        if self.palette not in ("aura","ocean","graphite") or self.theme not in ("light","dark","system","time"):
            raise ValueError("Invalid UI preferences")
