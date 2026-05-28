# Troubleshooting

## iPhone Simulator discovery

The iPhone Simulator may fail to discover SoundTouch speakers over mDNS/Bonjour even when Mac Catalyst on the same machine can see them.

If that happens during local testing:

- use **Manual connect**
- enter host `192.168.178.31`
- enter port `8090`

This is a local testing workaround and is intentionally **not** baked into app behavior.
