"""Check recurring commutes and seat concurrency over ordinary HTTP requests."""
import datetime as dt
import re
import tempfile
import uuid

import journey as j
from local_api import local_api
from operations import Forms


def check(folder):
    with local_api(folder) as admin:
        a = j.session("03000000001","Customer")
        b = j.session("03000000004","Customer")
        driver = j.session("03000000002","Partner")
        other_driver = j.session("03000000003","Partner")
        j.api("me",{"name":"First passenger"},a)
        j.api("me",{"name":"Second passenger"},b)
        driver_id = Forms(admin.page("/admin/riders?q=Demo%20Rider%20A")).fields("/admin/review")["id"]
        first = dt.datetime.now(dt.timezone(dt.timedelta(hours=5))).date() + dt.timedelta(days=1)
        series = str(uuid.uuid4())
        schedule = dict(series=series,rider=driver_id,company="",pickup="Station",destination="Office",
                        first=first.isoformat(),last=(first+dt.timedelta(days=1)).isoformat(),time="08:30",
                        repeat="Daily",duration="35",capacity="1",fare="125.50")
        admin.page("/admin/commutes")
        admin.page("/admin/commutes",schedule,302)
        admin.page("/admin/commutes",schedule,302)
        admin.page("/admin/commutes",dict(schedule, series=str(uuid.uuid4())),409)
        departures = j.api("customer/commutes",token=a)[1]
        assert len(departures)==2 and all(d["seatFarePaisa"]==12550 for d in departures)
        assert all(d["seriesId"]==series and d["startUtc"][11:16]=="03:30" for d in departures)
        d0, d1 = (d["id"] for d in departures)
        assert len(j.api("partner/commutes",token=driver)[1])==2
        assert not j.api("partner/commutes",token=other_driver)[1]
        def reserve(person, departure, whole=False, ok=(200,)):
            return j.api("customer/commutes/"+departure+"/reserve",{"series":whole},person,ok=ok)
        def cancel(person, departure, whole=False):
            return j.api("customer/commutes/"+departure+"/cancel",{"series":whole},person)
        outcomes = j.parallel([lambda token=t: reserve(token,d0,ok=(200,409))[0] for t in (a,b)])
        assert sorted(outcomes)==[200,409], outcomes
        winner, loser = (a,b) if outcomes[0]==200 else (b,a)
        reserve(winner,d0)
        reserve(loser,d0,True,(409,))
        assert j.api("customer/commutes",token=loser)[1][1]["available"]==1
        reserve(winner,d0,True)
        manifest = "partner/commutes/"+d1+"/manifest"
        assert len(j.api(manifest,token=driver)[1])==1
        j.api(manifest,token=other_driver,ok=(404,))
        j.api(manifest,token=loser,ok=(403,))
        cancel(winner,d0,True)
        assert all(d["available"]==1 for d in j.api("customer/commutes",token=loser)[1])
        admin.page("/admin/companies",{"name":"Commute customer"},302)
        company = re.search(r"/admin/companies/([a-f0-9-]{36})",admin.page("/admin/companies"))[1]
        admin.page("/admin/companies/"+company+"/members",{"phone":"03000000001"},302)
        company_series = str(uuid.uuid4())
        admin.page("/admin/commutes",dict(schedule, series=company_series, time="15:45", company=company, repeat="Once"),302)
        private = next(d for d in j.api("customer/commutes",token=a)[1] if d["companyOnly"])
        assert all(d["seriesId"]!=company_series for d in j.api("customer/commutes",token=b)[1])
        reserve(b,private["id"],ok=(403,404))
        reserve(a,private["id"])
        assert j.api("partner/commutes/"+private["id"]+"/manifest",token=driver)[1]==["First passenger"]
        print("PASS recurring dates and Pakistan time, duplicate schedule retries, overlapping departures, last-seat race, series atomicity, cancellations, company eligibility and private driver manifests")


if __name__=="__main__":
    with tempfile.TemporaryDirectory(prefix="qr-commutes-") as folder:
        check(folder)
