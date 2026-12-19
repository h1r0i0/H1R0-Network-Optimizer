"""Offline fixture transport. Never connects to a router."""
from src.provider_shield import authorize
from copy import deepcopy
_FIXTURES = {"read_status":{"connected":True,"simulated":True},"read_devices":[],"read_wifi":{"enabled":True,"simulated":True},"read_health":{"cpu":12,"ram":34,"simulated":True}}
def request(action, payload):
    if not authorize(action,payload,ready=True):
        raise PermissionError("Provider Shield denied request")
    return deepcopy(_FIXTURES[action])
