"""Offline laboratory archive for opaque OpenWrt configuration bytes.

The operator supplies the independently verified target, Vault and trusted
head. No path, network, extraction or installation interface is provided.
"""
from dataclasses import dataclass, field
from hashlib import sha256
import re

from .vault import HEADER, LIMIT, Vault, VaultError

RETAIN = 4
MAX_VERSION = (1 << 63) - 1
History = tuple[bytes, ...]


def _version(number):
    if type(number) is not int or not 1 <= number <= MAX_VERSION:
        raise VaultError('Invalid backup version')
    return number.to_bytes(8, 'big')


@dataclass(frozen=True)
class Target:
    device_id: str = field(repr=False)
    board: str
    revision: str
    firmware: str

    def __post_init__(self):
        for value in (self.device_id, self.board, self.revision, self.firmware):
            if (type(value) is not str or not 1 <= len(value) <= 64
                    or not re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9.,_+-]*', value)
                    or value.lower() in ('unknown', 'none', 'null', 'unspecified', 'na')):
                raise VaultError('Missing or invalid target identity')

    def context(self, version: int) -> bytes:
        # NUL is excluded from all four fields. The digest fits Vault's AAD limit.
        identity = '\0'.join((self.device_id, self.board, self.revision, self.firmware))
        return b'H1R0/openwrt/config/v1/' + sha256(identity.encode('ascii')).digest() + _version(version)


@dataclass(frozen=True)
class Head:
    latest: int
    digest: bytes = field(repr=False)

    def __post_init__(self):
        _version(self.latest)
        if type(self.digest) is not bytes or len(self.digest) != 32:
            raise VaultError('Invalid history digest')


def _head(history: History, latest: int) -> Head:
    digest = sha256(b'H1R0/openwrt/history/v1/' + _version(latest))
    if type(history) is not tuple or len(history) != min(latest, RETAIN):
        raise VaultError('Incomplete backup history')
    for blob in history:
        if type(blob) is not bytes or not HEADER + 16 < len(blob) <= HEADER + 16 + LIMIT:
            raise VaultError('Invalid backup envelope')
        digest.update(len(blob).to_bytes(4, 'big'))
        digest.update(blob)
    return Head(latest, digest.digest())


def _check_inputs(vault, target):
    if type(vault) is not Vault or type(target) is not Target:
        raise VaultError('Expected a vault and a verified target')


def _seal(vault, target, version, data):
    if type(data) is not bytes or not 1 <= len(data) <= LIMIT:
        raise VaultError('Invalid backup data')
    context = target.context(version)
    blob = vault.seal(data, context)
    if vault.restore(blob, context) != data:
        raise VaultError('Backup verification failed')
    return blob


def create(vault: Vault, target: Target, data: bytes) -> tuple[History, Head]:
    """Explicit enrollment only. Never use to repair a missing head."""
    _check_inputs(vault, target)
    history = (_seal(vault, target, 1, data),)
    return history, _head(history, 1)


def preflight(vault: Vault, target: Target, history: History, trusted: Head) -> tuple[int, ...]:
    """Verify every retained record before reporting available versions."""
    _check_inputs(vault, target)
    if type(trusted) is not Head or _head(history, trusted.latest) != trusted:
        raise VaultError('Backup history does not match trusted state')
    versions = tuple(range(trusted.latest - len(history) + 1, trusted.latest + 1))
    for version, blob in zip(versions, history):
        vault.restore(blob, target.context(version))
    return versions


def append_backup(vault: Vault, target: Target, history: History, trusted: Head,
                  data: bytes) -> tuple[History, Head]:
    """Issue a candidate successor without modifying the current state."""
    preflight(vault, target, history, trusted)
    latest = trusted.latest + 1
    updated = (*history, _seal(vault, target, latest, data))[-RETAIN:]
    return updated, _head(updated, latest)


def recover(vault: Vault, target: Target, history: History, trusted: Head, version: int) -> bytes:
    """Return one explicitly selected version. Never fall back on failure."""
    _version(version)
    versions = preflight(vault, target, history, trusted)
    if version not in versions:
        raise VaultError('Backup version unavailable')
    return vault.restore(history[versions.index(version)], target.context(version))


def rotate(vault: Vault, target: Target, history: History, trusted: Head,
           replacement: Vault) -> tuple[History, Head]:
    """Rewrap all retained versions and issue a new head at the same version."""
    _check_inputs(replacement, target)
    versions = preflight(vault, target, history, trusted)
    updated = tuple(vault.rotate(blob, target.context(version), replacement)
                    for version, blob in zip(versions, history))
    return updated, _head(updated, trusted.latest)
