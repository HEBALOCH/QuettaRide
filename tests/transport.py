"""HTTP transport shared by local Kestrel and the in-process ASP.NET integration host."""
import concurrent.futures
import base64
import itertools
import json
import os
import threading
import urllib.error
import urllib.request


def apphost(dll):
    path = dll.with_suffix(".exe" if os.name == "nt" else "")
    if not path.is_file():
        raise FileNotFoundError(f"Build the application executable for this test configuration: {path}")
    return str(path)


def local_environment(**settings):
    # Only inherit runtime paths. Provider credentials, profilers and telemetry exporters belong to the host.
    system = {"PATH","PATHEXT","SYSTEMROOT","SYSTEMDRIVE","WINDIR","TEMP","TMP","TMPDIR","COMSPEC","HOME",
              "USERPROFILE","LOCALAPPDATA","APPDATA","PROGRAMDATA","PROGRAMFILES","PROGRAMFILES(X86)",
              "PROGRAMW6432","DOTNET_ROOT","DOTNET_ROOT_X64","DOTNET_ROOT_ARM64","LANG","TZ","LD_LIBRARY_PATH"}
    env = {k:v for k,v in os.environ.items() if k.upper() in system}
    return dict(env, **settings, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_EnableDiagnostics="0",
                CORECLR_ENABLE_PROFILING="0", OTEL_SDK_DISABLED="true", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true",
                HTTP_PROXY="http://127.0.0.1:1", HTTPS_PROXY="http://127.0.0.1:1", ALL_PROXY="http://127.0.0.1:1",
                NO_PROXY="127.0.0.1,localhost,::1")


class TestHost:
    def __init__(self, process):
        self.process = process
        self.pending = {}
        self.lock = threading.Lock()
        self.ids = itertools.count()
        threading.Thread(target=self._read, daemon=True).start()

    def _read(self):
        try:
            for line in self.process.stdout:
                response = json.loads(line)
                with self.lock:
                    future = self.pending.pop(response["Id"])
                future.set_result((response["Status"], response["Body"], response["Cookies"]))
        finally:
            with self.lock:
                for future in self.pending.values():
                    future.set_exception(RuntimeError("Test host exited"))
                self.pending.clear()

    def send(self, path, body, headers, method=None):
        with self.lock:
            key = next(self.ids)
            future = concurrent.futures.Future()
            self.pending[key] = future
            encoded = isinstance(body, bytes)
            payload = dict(Id=key, Method=method or ("GET" if body is None else "POST"), Path=path,
                           Body=base64.b64encode(body).decode() if encoded else body, Headers=headers, Binary=encoded)
            self.process.stdin.write(json.dumps(payload) + "\n")
            self.process.stdin.flush()
        return future.result(timeout=45)


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def network(address, path, body, headers, method=None):
    request = urllib.request.Request(address + path, body.encode() if isinstance(body,str) else body, headers, method=method)
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
    try:
        response = opener.open(request, timeout=20)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        return response.status, response.read().decode(errors="replace"), response.headers.get_all("Set-Cookie") or []
