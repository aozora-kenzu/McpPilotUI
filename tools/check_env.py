"""Cek tool Python yang dibutuhkan tools/ di McpPilotUI (fontTools, Pillow)."""
import sys

for mod in ("fontTools", "PIL"):
    try:
        m = __import__(mod)
        print(mod, "OK", getattr(m, "__version__", "?"))
    except Exception as exc:  # noqa: BLE001 - laporan saja
        print(mod, "MISSING", exc)

print("python", sys.version.split()[0])
