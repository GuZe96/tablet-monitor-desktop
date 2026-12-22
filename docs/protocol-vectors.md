# Protocol test vectors

Used by the PC and Android tests (hexadecimal).

- Ping, timestamp 1: `00000008 05 0000000000000001`
- Hello v1 2560x1600 320dpi 60fps H.264, token 00..0f (payload only): `0001 00000A00 00000640 00000140 003C 01 000102030405060708090A0B0C0D0E0F`
- Length 8 MiB + 1: `00800001 05` -> error
- Bye from the PC, one byte with the reason: `00000001 07 01` wrong key, `02` wrong version, `03` the video did not start.
  Older versions send no Bye, and close on any they receive.
