"""Verify CLI authenticator enrollment and sign-in for a disposable administrator.

Build QuettaRide.Api, then run python tests/mfa.py in a private terminal.
Enter the time-based code when the CLI prompts. No live account is changed.
"""
import base64
from contextlib import closing
import hashlib
import hmac
import os
import pathlib
import secrets
import socket
import sqlite3
import subprocess
import tempfile
import time

from operations import Operator
from transport import network

ROOT = pathlib.Path(__file__).resolve().parents[1]
API = ROOT / "src/QuettaRide.Api"
DLL = API / "bin/Debug/net10.0/QuettaRide.Api.dll"


def disposable_code(directory):
    path = pathlib.Path(directory).resolve()
    if path.parent != ROOT / ".local" or not path.name.startswith("qr-mfa-"):
        raise ValueError("Expected a disposable MFA fixture.")
    with closing(sqlite3.connect((path / "development.db").as_uri() + "?mode=ro", uri=True)) as db:
        key, = db.execute("""
            SELECT t.Value FROM AspNetUserTokens t JOIN AspNetUsers u ON t.UserId = u.Id
            WHERE u.NormalizedUserName = 'MFA-TEST' AND t.Name = 'AuthenticatorKey'
        """).fetchone()
    counter = int(time.time() // 30).to_bytes(8, "big")
    digest = hmac.digest(base64.b32decode(key), counter, hashlib.sha1)
    start = digest[-1] & 15
    value = int.from_bytes(digest[start:start+4], "big") & 0x7fffffff
    return f"{value % 1000000:06d}"


def check(data):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        address = "http://127.0.0.1:" + str(sock.getsockname()[1])
    password = "Qr!" + secrets.token_urlsafe(24)
    env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", DOTNET_ENVIRONMENT="Development",
               DataDirectory=data, Development__Simulation="true", Development__UsePostgres="false",
               Bootstrap__User="mfa-test", ASPNETCORE_URLS=address)
    subprocess.run(["dotnet", str(DLL), "--bootstrap"], cwd=API,
                   env=dict(env, Bootstrap__Password=password), check=True, timeout=45,
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    print("Disposable fixture:", pathlib.Path(data).name, flush=True)
    subprocess.run(["dotnet", str(DLL), "--enroll-mfa"], env=env, cwd=API, check=True, timeout=120)
    server = subprocess.Popen(["dotnet", str(DLL)], env=env, cwd=API,
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        def send(path, body=None, headers=None):
            return network(address, path, body, headers or {})

        for _ in range(100):
            if server.poll() is not None:
                raise RuntimeError("Disposable server exited.")
            try:
                if send("/health/ready")[0] == 200:
                    break
            except OSError:
                pass
            time.sleep(.2)
        else:
            raise RuntimeError("Disposable server did not become ready.")
        operator = Operator(send)
        operator.page("/admin/login")
        for invalid in ("", "invalid"):
            operator.page("/admin/login", {"user":"mfa-test", "password":password, "code":invalid})
            assert "qr.ops" not in operator.cookies
            operator.page("/admin", expected=302)
        operator.page("/admin/login", {"user":"mfa-test", "password":password,
                                       "code":disposable_code(data)}, 302)
        assert "qr.ops" in operator.cookies
        operator.page("/admin")
        print("PASS: CLI enrollment, missing and invalid authenticator denied, valid TOTP admin sign-in.")
    finally:
        server.terminate()
        server.wait(timeout=15)


if __name__ == "__main__":
    (ROOT / ".local").mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="qr-mfa-", dir=ROOT / ".local") as folder:
        check(folder)
