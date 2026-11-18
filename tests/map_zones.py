"""Publish map rules through staff forms and exercise rider and customer entry points."""
import datetime
import json
import re
import tempfile
import uuid
from admin_dashboard import in_process_api
from operations import Forms, Operator
import journey as j


with tempfile.TemporaryDirectory() as folder, in_process_api(folder) as admin:
    save = "/admin/zones/save"
    editor = admin.page("/admin/zones")
    form = Forms(editor).fields(save)
    rider_id = re.search(r"<option value='([0-9a-f-]+)'[^>]*>Demo Rider A", editor)[1]
    password = "Qr!" + uuid.uuid4().hex
    admin.page("/admin/access/new", {"name":"fares","password":password,"grant.settings":"on"},302)
    limited = Operator(j.send)
    limited.login("fares",password)
    limited.page("/admin/zones",expected=302)
    limited.page(save,form,302)
    customer=j.session("03000000001","Customer")
    partner=j.session("03000000002","Partner")
    places=j.api("places?q=",token=customer)[1]
    pickup,dest=places[:2]
    route=dict(pickup=pickup,destination=dest)
    lat,lng=pickup["lat"],pickup["lng"]
    def points(*coords):
        return json.dumps([dict(lat=a,lng=b) for a,b in coords])
    def publish(fields,status=302):
        admin.page(save,fields,status)
    def edit(key):
        return Forms(admin.page("/admin/zones?edit="+key)).fields(save)
    fix=dict(lat=lat,lng=lng,accuracy=6,observed=datetime.datetime.now(datetime.timezone.utc).isoformat())
    j.api("partner/location",fix,partner)
    j.api("partner/online",{"online":True},partner)
    old=j.api("customer/quotes",route,customer)[1]
    road=dict(form,name="Market road",kind="Road",radius=25,enabled="on",reason="Street works",
              geometry=points((lat,lng-.002),(lat,lng+.002)))
    publish(road)
    publish(road,409)
    visible=j.api("map-restrictions")[1]
    assert len(visible)==1 and visible[0]["radius"]==25 and len(visible[0]["points"])==2
    for a,b in [(pickup,dest),(dest,pickup),(dict(pickup,lat=lat+.0001),dest)]:
        j.api("customer/quotes",dict(pickup=a,destination=b),customer,ok=(422,))
    j.api("customer/quotes",dict(pickup=dict(pickup,lat=lat+.001),destination=dest),customer)
    j.api("customer/book",dict(operation=uuid.uuid4().hex,quoteId=old["id"]),customer,ok=(422,))
    j.api("partner/online",{"online":True},partner,ok=(422,))
    def available():
        return j.api(f"customer/availability?lat={lat}&lng={lng}&vehicleType=Bike",token=customer)[1]["available"]
    assert available()==0
    paused=dict(road,version=edit(road["id"])["version"]);paused.pop("enabled");publish(paused)
    assert not j.api("map-restrictions")[1] and available()==1
    form=Forms(admin.page("/admin/zones")).fields(save)
    polygon=points((lat-.002,lng-.002),(lat-.002,lng+.002),(lat+.002,lng+.002),(lat+.002,lng-.002))
    area=dict(form,kind="Area",name="Closed block",reason="Road works",geometry=polygon,enabled="on")
    publish(dict(area,geometry=points((lat,lng),(lat+.002,lng+.002),(lat,lng+.002),(lat+.002,lng))),400)
    publish(area)
    j.api("customer/quotes",route,customer,ok=(422,))
    updated=dict(area,version=edit(area["id"])["version"]);updated.pop("enabled");publish(updated)
    fields=Forms(admin.page("/admin/zones")).fields(save)
    territory=dict(id=fields["id"],version=0,kind="Territory",name="Rider A pickups",reason="Fleet assignment",enabled="on",
                   pickup="on",online="on",geometry=polygon,rider=rider_id,vehicle="Bike")
    publish(territory)
    assert not j.api("map-restrictions")[1] and available()==1
    j.api("customer/quotes",route,customer)
    outside=j.api(f"customer/availability?lat={dest['lat']}&lng={dest['lng']}&vehicleType=Bike",token=customer)[1]
    assert outside["available"]==0
    assert "Published map zone" in admin.page("/admin/activity?q=Fleet+assignment")
print("PASS road buffer, polygon, stale quote, pause, roles, rider territory, dispatch availability and audit.")
