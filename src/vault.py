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
