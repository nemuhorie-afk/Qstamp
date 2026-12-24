"""Build Qstamp Portable using only the Python standard library."""
import base64
import json
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

ROOT = Path(__file__).resolve().parent
FILES = ('Start.cmd', 'Panel-3.1.3.cs', 'Qstamp-3.1.3.html', '使用说明.txt', '局域网同步说明-3.1.3.txt', 'TestSync.cmd', 'TestPreview.cmd')


def encode(data):
    return base64.b64encode(data).decode("ascii")


def build():
    payload = {name: (ROOT / name).read_bytes() for name in FILES}
    bundle = {name: encode(data) for name, data in payload.items()}
    template = (ROOT / "packer-template.html").read_text(encoding="utf-8")
    if template.count("__BUNDLE__") != 1:
        raise ValueError("Expected one bundle marker in the packer template")
    bundle["template"] = encode(template.encode("utf-8"))
    content = json.dumps(bundle, ensure_ascii=False, separators=(",", ":"))
    payload["MakePortable.html"] = template.replace("__BUNDLE__", content).encode("utf-8")
    (ROOT / "MakePortable.html").write_bytes(payload["MakePortable.html"])
    output = ROOT / "Qstamp-3.1.3-Portable.zip"
    with ZipFile(output, "w", ZIP_DEFLATED) as archive:
        for name, data in payload.items():
            archive.writestr("Qstamp-Portable/" + name, data)
        archive.writestr("Qstamp-Portable/TrayIcon/", b"")
    with ZipFile(output) as archive:
        if archive.testzip() is not None:
            raise ValueError("ZIP verification failed")
    print(output.name)

    update = ROOT / "Qstamp-3.1.3-Update.zip"
    with ZipFile(update, "w", ZIP_DEFLATED) as archive:
        for name in ("Panel-3.1.3.cs", "Qstamp-3.1.3.html", "局域网同步说明-3.1.3.txt"):
            archive.writestr(name, payload[name])
        archive.writestr("更新说明-3.1.3.txt", (ROOT / "更新说明-3.1.3.txt").read_bytes())
        archive.writestr("StartPanel-3.1.3.cmd", payload["Start.cmd"])
        archive.writestr("MakePortable-3.1.3.html", payload["MakePortable.html"])
        for kind, arg in (("Sync", "--sync-self-test"), ("Preview", "--preview-self-test")):
            cmd = '@echo off\r\ncall "%~dp0StartPanel-3.1.3.cmd" ' + arg + '\r\n'
            archive.writestr("Test" + kind + "-3.1.3.cmd", cmd.encode("ascii"))
    with ZipFile(update) as archive:
        if archive.testzip() is not None:
            raise ValueError("Update ZIP verification failed")
    print(update.name)


if __name__ == "__main__":
    build()
