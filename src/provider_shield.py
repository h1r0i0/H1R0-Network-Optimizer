"""Strict read-only policy. No router transport or command execution."""
from typing import Any

READ_ACTIONS = frozenset({"read_status", "read_devices", "read_wifi", "read_health"})


def recovery_blockers(observed):
    """Describe missing evidence without returning identifiers or authorizing writes.

    Each fact denotes independent verification. A verified untagged WAN is
    distinct from an absent VLAN field. PC and VPN observations cannot prove WAN.
    """
    required = ("wan_protocol", "wan_mac", "wan_dns_mode", "wan_mtu", "wan_vlan",
                "wan_link_mode", "ipv6_mode", "bootloader", "individual_backup",
                "isolated_restore", "independent_uplink", "rollback_observer")
    if type(observed) is not dict:
        return required
    return tuple(fact for fact in required if observed.get(fact) is not True)


def authorize(action: Any, payload: Any, *, ready: bool = False) -> bool:
    if ready is not True or type(action) is not str or type(payload) is not dict:
        return False
    return action in READ_ACTIONS and not payload
