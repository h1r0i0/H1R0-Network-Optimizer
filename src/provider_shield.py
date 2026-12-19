"""Strict read-only policy. No router transport or command execution."""
from typing import Any

READ_ACTIONS = frozenset({"read_status", "read_devices", "read_wifi", "read_health"})
def authorize(action: Any, payload: Any, *, ready: bool = False) -> bool:
    if ready is not True or type(action) is not str or type(payload) is not dict:
        return False
    return action in READ_ACTIONS and not payload
