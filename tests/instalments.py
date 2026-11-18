"""Run instalment referral tests against isolated Kestrel application hosts without contacting any provider."""
import os
import pathlib
import socket
import subprocess
import tempfile
import time
import uuid
from contextlib import contextmanager

import journey as j
from operations import Operator


def check(directory):
    dll = pathlib.Path(os.environ.get("QR_API_TEST_DLL", j.DLL)).resolve()
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        j.PORT = sock.getsockname()[1]
    pwd = "Qa!" + uuid.uuid4().hex
    env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", Development__Simulation="true",
               Development__UsePostgres="false", DataDirectory=str(directory), ASPNETCORE_URLS=f"http://127.0.0.1:{j.PORT}")
    api_root = j.ROOT / "src/QuettaRide.Api"
    with (directory / "server.log").open("ab") as log:
        subprocess.run(["dotnet", dll, "--bootstrap"], cwd=api_root, stdout=log, stderr=log, check=True, timeout=60,
                       env=dict(env, Bootstrap__User="instalment-admin", Bootstrap__Password=pwd))

        @contextmanager
        def server(**settings):
            local = dict(env, **{"Shopping__Instalments__" + k: v for k, v in settings.items()})
            process = subprocess.Popen(["dotnet", dll], cwd=api_root, env=local, stdout=log, stderr=log)
            try:
                deadline = time.monotonic() + 40
                while time.monotonic() < deadline:
                    assert process.poll() is None, "API exited"
                    try:
                        if j.send("/health/ready")[0] == 200:
                            break
                    except OSError:
                        pass
                    time.sleep(.2)
                else:
                    raise AssertionError("API startup timed out")
                yield
            finally:
                process.terminate()
                process.wait(timeout=20)

        terms = dict(StoreIds__0="station-demo", ProviderName="Test provider", ApplicationUrl="https://lender.example/apply",
                     Terms="Test terms for the selected merchandise. Delivery is paid separately.")
        basket = dict(storeId="station-demo", items=[dict(sku="milk", quantity=1)],
                      destination=dict(name="Test entrance", lat=30.201, lng=67.014))
        with server():
            customer = j.session("03000000001", "Customer")
            other = j.session("03000000004", "Customer")
            rider = j.session("03000000002", "Partner")
            admin = Operator(j.send)
            admin.login("instalment-admin", pwd)
            admin.page("/admin/staff", dict(name="instalment-support", password=pwd, role="Support"), 302)
            admin.page("/admin/staff", dict(name="instalment-finance", password=pwd, role="Finance"), 302)
            disabled = j.api("customer/shops/estimate", basket, customer)[1]
            assert disabled["instalments"] is None
            j.api("customer/instalments", dict(quoteId=disabled["quote"]["id"], revision="none", consent=True), customer, ok=(409,))

        for override in ({"ApplicationUrl": "http://lender.example"}, {"Terms": ""}, {"StoreIds__0": "other-store"}):
            with server(**dict(terms, **override)):
                assert j.api("customer/shops/estimate", basket, customer)[1]["instalments"] is None

        with server(**terms):
            estimate = j.api("customer/shops/estimate", basket, customer)[1]
            offer = estimate["instalments"]
            assert offer["terms"] == terms["Terms"] and offer["applicationUrl"] == terms["ApplicationUrl"]
            request = dict(quoteId=estimate["quote"]["id"], revision=offer["revision"], consent=True)
            j.api("customer/instalments", dict(request, consent=False), customer, ok=(400,))
            j.api("customer/instalments", dict(request, revision="stale"), customer, ok=(409,))
            j.api("customer/instalments", request, other, ok=(404,))
            j.api("customer/instalments", request, rider, ok=(403,))
            record = j.api("customer/instalments", request, customer)[1]
            assert record["status"] == "Awaiting provider" and record["applicationUrl"] == terms["ApplicationUrl"]
            assert j.api("customer/instalments", request, customer)[1] == record
            url = "/admin/instalments/" + record["id"]
            detail = "customer/instalments/" + record["id"]
            j.api(detail, token=other, ok=(404,))
            assert j.api("customer/instalments", token=other)[1] == []
            assert j.api("active", token=customer)[1]["trip"] is None
            support = Operator(j.send)
            support.login("instalment-support", pwd)
            support.page("/admin/instalments", expected=302)
            support.page(url, dict(decision="Provider approved", reference="REF-1"), 302)
            assert j.api(detail, token=customer)[1]["status"] == "Awaiting provider"
            finance = Operator(j.send)
            finance.login("instalment-finance", pwd)
            assert record["id"] in finance.page("/admin/instalments")
            finance.page(url, dict(decision="Choose a decision", reference="REF-1"), 400)
            finance.page(url, dict(decision="Provider approved", reference=""), 400)
            finance.page(url, dict(decision="Provider approved", reference="L-123"), 302)
            done = j.api(detail, token=customer)[1]
            assert done["status"] == "Provider approved" and done["applicationUrl"] is None
            assert done["acceptedTerms"] == terms["Terms"] and done["reviewedAt"]
            assert j.api("active", token=customer)[1]["trip"] is None and j.api("history", token=customer)[1] == []
            assert len(j.api("customer/instalments", token=customer)[1]) == 1
            second = j.api("customer/shops/estimate", basket, other)[1]
            other_record = j.api("customer/instalments", dict(request, quoteId=second["quote"]["id"]), other)[1]

        with server():
            old = j.api("customer/instalments/" + other_record["id"], token=other)[1]
            assert old["status"] == "Awaiting provider" and old["applicationUrl"] is None
            assert j.api(detail, token=customer)[1]["status"] == "Provider approved"
            cod = j.api("customer/shops/estimate", basket, other)[1]
            order = j.api("customer/shops/checkout", dict(quoteId=cod["quote"]["id"], operation=str(uuid.uuid4()),
                          recipientName="Test customer", recipientPhone="03000000004"), other)[1]
            assert order["state"] == "Searching"


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="qr-instalments-") as folder:
        check(pathlib.Path(folder))
    print("PASS instalments: merchant and HTTPS gating, consent, ownership, finance decisions, independent COD and no automatic fulfilment")