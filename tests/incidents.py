"""Check private trip incident reporting and optional policy-based insurer intake."""
import datetime as dt
import os
import pathlib
import subprocess
import sys
import tempfile
import uuid

import journey as j
from operations import Operator
from transport import TestHost


def check(dll, folder, configured):
    env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", Development__Simulation="true",
               Development__UsePostgres="false", DataDirectory=folder, Logging__LogLevel__Default="Warning",
               InsuranceIntake__Enabled=str(configured))
    if configured:
        now = dt.datetime.now(dt.timezone.utc)
        env.update(InsuranceIntake__Insurer="Fixture insurer", InsuranceIntake__PolicyReference="fixture-policy",
                   InsuranceIntake__ClaimsPhone="+923001111111", InsuranceIntake__TermsUrl="https://terms.invalid/policy",
                   InsuranceIntake__Disclosure="Fixture policy disclosure for testing only.",
                   InsuranceIntake__EffectiveFromUtc=(now - dt.timedelta(days=1)).isoformat(),
                   InsuranceIntake__EffectiveUntilUtc=(now + dt.timedelta(days=1)).isoformat(),
                   InsuranceIntake__ServiceTypes__0="Ride")
    password="Test!"+uuid.uuid4().hex
    api_dll=dll.parent/"QuettaRide.Api.dll"
    with open(pathlib.Path(folder)/"server.log","w",encoding="utf-8") as log:
        subprocess.run(["dotnet",str(api_dll),"--bootstrap"],cwd=j.ROOT/"src/QuettaRide.Api",
                       env=dict(env,Bootstrap__User="incident-admin",Bootstrap__Password=password),
                       stdout=log,stderr=log,timeout=40,check=True)
        proc=subprocess.Popen(["dotnet",str(dll)],cwd=j.ROOT,env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,
                              stderr=log,text=True,encoding="utf-8")
        j.host=TestHost(proc)
        try:
            buyer=j.session("03000000001","Customer")
            rider=j.session("03000000002","Partner")
            places=j.api("places?q=",token=buyer)[1]
            quote=j.api("customer/quotes",dict(pickup=places[0],destination=places[1]),buyer)[1]
            trip=j.api("customer/book",dict(quoteId=quote["id"],note="",operation=str(uuid.uuid4())),buyer)[1]
            path="trips/"+trip["id"]+"/incidents"
            assert j.api(path,token=buyer)[1]["reports"]==[]
            available=j.api(path,token=buyer)[1]["policy"]
            assert bool(available)==configured
            j.api(path,token=rider,ok=(404,))
            incident=dict(operation=str(uuid.uuid4()),kind="SafetyConcern",occurred=dt.datetime.now(dt.timezone.utc).isoformat(),
                          summary="Private test incident detail")
            j.api(path,dict(incident,kind="bogus"),buyer,ok=(400,))
            claim=dict(incident,operation=str(uuid.uuid4()),requestInsurerReview=True,consentToShare=False,
                       policyReference="fixture-policy",expensesPaisa=23000)
            j.api(path,claim,buyer,ok=(409,))
            claim["consentToShare"]=True
            if not configured:
                j.api(path,claim,buyer,ok=(409,))
            case=j.api(path,incident,buyer)[1]
            assert j.api(path,incident,buyer)[1]==case
            j.api(path,dict(incident,summary="Changed after submission"),buyer,ok=(409,))
            admin=Operator(j.send)
            admin.login("incident-admin",password)
            admin.page("/admin/settings")
            admin.page("/admin/staff",dict(name="incident-finance",password=password,role="Finance"),302)
            limited=Operator(j.send)
            limited.login("incident-finance",password)
            limited.page("/admin/support",expected=302)
            review=admin.page("/admin/support")
            assert incident["summary"] in review and "SafetyConcern" in review
            safety_ref="/admin/incidents/"+case["id"]+"/reference"
            admin.page(safety_ref,{"reference":"unsafe-ref"},404)
            if configured:
                j.api(path,dict(claim,policyReference="different"),buyer,ok=(409,))
                case=j.api(path,claim,buyer)[1]
                assert j.api(path,claim,buyer)[1]==case
                assert "Reporter consented" in admin.page("/admin/support")
                ref="/admin/incidents/"+case["id"]+"/reference"
                limited.page(ref,dict(reference="blocked"),302)
                admin.page(ref,dict(reference="CASE-123"),302)
                admin.page(ref,dict(reference="CASE-123"),302)
                admin.page(ref,dict(reference="changed"),409)
                report=next(r for r in j.api(path,token=buyer)[1]["reports"] if r["id"]==case["id"])
                assert report["insurerReference"]=="CASE-123"
            assert not j.api("support",token=rider)[1]
            print("PASS private incident and support workflow"+(" with consent, policy and insurer reference" if configured else " without configured insurance"))
        finally:
            proc.stdin.close()
            proc.wait(timeout=30)
            j.host=None


if __name__=="__main__":
    dll=pathlib.Path(sys.argv[1]).resolve() if len(sys.argv)>1 else j.ROOT/"tests/QuettaRide.TestHost/bin/Debug/net10.0/QuettaRide.TestHost.dll"
    for configured in (False,True):
        with tempfile.TemporaryDirectory(prefix="qr-incidents-") as folder:
            check(dll,folder,configured)
