"""Exercise the partner onboarding course against the real ASP.NET pipeline and a disposable SQLite database."""
import json
import html
import os
from pathlib import Path
import subprocess
import sqlite3
import tempfile
import uuid
from contextlib import closing

from operations import Operator
from transport import TestHost


ROOT = Path(__file__).resolve().parents[1]
DEFAULT_HOST = ROOT / "tests/QuettaRide.TestHost/bin/Debug/net10.0/QuettaRide.TestHost.dll"


def verify(host_dll, data_directory):
    environment = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", Development__Simulation="true",
                       Development__UsePostgres="false", DataDirectory=str(data_directory))
    password = "Qa!" + uuid.uuid4().hex
    api_dll = host_dll.with_name("QuettaRide.Api.dll")
    with (data_directory / "test.log").open("ab") as log:
        subprocess.run(["dotnet", api_dll, "--bootstrap"], cwd=ROOT / "src/QuettaRide.Api",
                       env=dict(environment, Bootstrap__User="training-reviewer", Bootstrap__Password=password),
                       stdout=log, stderr=log, check=True, timeout=60)
        # Model a seeded installation from before onboarding existed. The regular startup must upgrade it.
        with closing(sqlite3.connect(data_directory / "development.db")) as legacy:
            legacy.execute('ALTER TABLE "TrainingCompletion" RENAME TO "EarlierTrainingFixture"')
            legacy.commit()

        def start():
            process = subprocess.Popen(["dotnet", host_dll], cwd=ROOT, env=environment, stdin=subprocess.PIPE,
                                       stdout=subprocess.PIPE, stderr=log, text=True, encoding="utf-8")
            return process, TestHost(process)

        def call(path, data=None, token=None, expected=200):
            headers = {"Content-Type": "application/json"}
            if token:
                headers["Authorization"] = "Bearer " + token
            status, body, _ = host.send("/api/" + path, None if data is None else json.dumps(data), headers)
            assert status == expected, (path, status, body)
            if status == 200:
                return json.loads(body)

        def login(phone, role):
            proof = call("auth/request", {"phone": phone, "role": role})
            return call("auth/verify", {"challenge": proof["challenge"], "code": proof["developmentCode"]})["accessToken"]

        def dashboard():
            operator = Operator(host.send)
            operator.login("training-reviewer", password)
            return html.unescape(operator.page("/admin/riders"))

        def close():
            process.stdin.close()
            try:
                process.wait(timeout=15)
            except subprocess.TimeoutExpired:
                process.terminate()
                process.wait(timeout=15)

        process, host = start()
        try:
            call("partner/training", expected=401)
            customer = login("03000000001", "Customer")
            call("partner/training", token=customer, expected=403)
            rider = login("03000000002", "Partner")
            other = login("03000000003", "Partner")
            initial = call("partner/training", token=rider)
            assert initial["completion"] is None
            assert "Onboarding v1 pending" in dashboard()
            assert len(initial["lessons"]) == 3
            for lesson in initial["lessons"]:
                for field in ("title", "body", "question"):
                    assert lesson[field]["en"] and lesson[field]["ur"]
                assert len(lesson["choices"]) == 3 and "correct" not in lesson
            version = initial["version"]
            correct = {"pickup": "meet", "cash": "received", "support": "trip"}
            call("partner/training", dict(version=version, answers={}), rider, 400)
            call("partner/training", dict(version=version - 1, answers=correct), rider, 409)
            call("partner/training", dict(version=version, answers=dict(correct, cash="unknown")), rider, 400)
            failed = call("partner/training", dict(version=version, answers=dict(correct, cash="estimate")), rider)
            assert failed["score"] == 2 and failed["retry"] == ["cash"] and failed["completion"] is None
            completed = call("partner/training", dict(version=version, answers=correct), rider)
            result = completed["completion"]
            assert completed["retry"] == [] and result["version"] == version and result["score"] == result["total"] == 3
            repeat = call("partner/training", dict(version=version, answers=correct), rider)
            assert repeat["completion"] == result
            assert call("partner/training", token=other)["completion"] is None
            assert "Completed v1 · 3/3" in dashboard()
        finally:
            close()
        process, host = start()
        try:
            assert call("partner/training", token=rider)["completion"] == result
        finally:
            close()


if __name__ == "__main__":
    host_dll = Path(os.environ.get("QR_TESTHOST_DLL", DEFAULT_HOST)).resolve()
    with tempfile.TemporaryDirectory(prefix="qr-training-") as temp:
        verify(host_dll, Path(temp))
    print("PASS partner onboarding: roles, bilingual lessons, grading, retries, admin review and restart persistence")
