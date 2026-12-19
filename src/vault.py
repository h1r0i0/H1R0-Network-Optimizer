"""Binary envelopes. The caller supplies independent keys from protected storage."""
from dataclasses import dataclass, field
import os

from cryptography.exceptions import InvalidTag
from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.ciphers.aead import AESGCM
from cryptography.hazmat.primitives.kdf.hkdf import HKDF

MAGIC = b'H1R0\x01'
HEADER = len(MAGIC) + 32 + 12
LIMIT = 16 * 1024 * 1024


class VaultError(ValueError):
    pass


@dataclass(frozen=True)
class Vault:
    key: bytes = field(repr=False)

    def __post_init__(self):
        if type(self.key) is not bytes or len(self.key) != 32:
            raise VaultError('Expected external 256-bit key')

    def _cipher(self, header):
        # Independent record keys even if a random 96-bit nonce repeats.
        salt = header[len(MAGIC):-12]
        key = HKDF(hashes.SHA256(), 32, salt, MAGIC).derive(self.key)
        return AESGCM(key)

    @staticmethod
    def _aad(header, context):
        if type(context) is not bytes or not 1 <= len(context) <= 256:
            raise VaultError('Missing or invalid trusted record identity')
        return header + context

    def seal(self, data: bytes, context: bytes) -> bytes:
        if type(data) is not bytes or len(data) > LIMIT:
            raise VaultError('Invalid input')
        header = MAGIC + os.urandom(44)
        return header + self._cipher(header).encrypt(
            header[-12:], data, self._aad(header, context))

    def restore(self, blob: bytes, context: bytes) -> bytes:
        if (type(blob) is not bytes or not HEADER + 16 <= len(blob) <= HEADER + LIMIT + 16
                or not blob.startswith(MAGIC)):
            raise VaultError('Invalid envelope')
        header = blob[:HEADER]
        try:
            return self._cipher(header).decrypt(
                header[-12:], blob[HEADER:], self._aad(header, context))
        except InvalidTag:
            raise VaultError('Authentication failed') from None

    def rotate(self, blob: bytes, context: bytes, replacement: 'Vault') -> bytes:
        if replacement.key == self.key:
            raise VaultError('Independent key required')
        clear = self.restore(blob, context)
        updated = replacement.seal(clear, context)
        if replacement.restore(updated, context) != clear:
            raise VaultError('Rotation verification failed')
        return updated


def recover_preferences(blob: bytes, recovery: bytes, passphrase: str) -> tuple[int, int, int]:
    """Recover only desktop preference indices supplied by an authorized caller."""
    from hashlib import pbkdf2_hmac, sha256

    if (type(blob) is not bytes or len(blob) != HEADER + 16 + 3 or
            type(recovery) is not bytes or len(recovery) != 22 + HEADER + 16 + 32 or
            not recovery.startswith(b'H1R0K\x01') or type(passphrase) is not str):
        raise VaultError('Invalid recovery input')
    try:
        phrase = passphrase.encode('utf-8')
    except UnicodeError:
        raise VaultError('Invalid recovery phrase') from None
    if not 16 <= len(phrase) <= 1024:
        raise VaultError('Invalid recovery phrase')
    prefix = recovery[:22]
    derived = pbkdf2_hmac('sha256', phrase, prefix[6:], 600_000, dklen=32)
    key = Vault(derived).restore(recovery[22:], prefix + sha256(blob).digest())
    mode, palette, interval = Vault(key).restore(blob, b'H1R0/desktop/preferences/v1')
    if mode > 3 or palette > 2 or interval > 3:
        raise VaultError('Invalid preferences')
    return mode, palette, interval
