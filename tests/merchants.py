"""Exercise staff-managed listings and locked customer shopping quotes."""
import tempfile
import uuid
import journey as j
from operations import Operator
from local_api import local_api


def check(admin):
    buyer = j.session("03000000001","Customer")
    password = "Qr!" + uuid.uuid4().hex
    root = "/admin/merchants"
    store_id = "test-market"
    url = root + "/" + store_id
    fields = {"id":store_id, "name":"Journey Market", "pickup":"Collection desk",
              "lat":"30.1943", "lng":"67.0", "listed":"on"}
    product = {"sku":"soap", "name":"Soap bar", "price":"45.45", "available":"on"}
    def catalog():
        return {s["id"]:s for s in j.api("customer/shops",token=buyer)[1]}
    admin.page(root)
    admin.page(root,dict(fields,id="bad/id"),400)
    admin.page(root,dict(fields,lat="91"),400)
    admin.page(root,fields,302)
    admin.page(root,fields,409)
    admin.page(url)
    admin.page(url+"/products",dict(product,price="12.345"),400)
    admin.page(url+"/products",product,302)
    admin.page(url+"/products",product,409)
    assert catalog()[store_id]["items"] == [{"sku":"soap","name":"Soap bar","unitPaisa":4545}]
    admin.page("/admin/settings")
    for role in ("Support","Dispatcher"):
        admin.page("/admin/staff",{"name":"merchant-"+role,"password":password,"role":role},302)
    support = Operator(j.send)
    support.login("merchant-Support",password)
    support.page(root,expected=302)
    support.page("/admin/shop-orders",expected=302)
    dispatcher = Operator(j.send)
    dispatcher.login("merchant-Dispatcher",password)
    dispatcher.page(url)
    dispatcher.page(url+"/products/soap",dict(product,price="1"),302)
    assert catalog()[store_id]["items"][0]["unitPaisa"] == 4545
    dest = {"name":"Receiver gate", "lat":30.201, "lng":67.014}
    cart = {"storeId":store_id, "destination":dest, "items":[{"sku":"soap","quantity":2}]}
    def estimate():
        return j.api("customer/shops/estimate",cart,buyer)[1]
    quote = estimate()
    order = {"quoteId":quote["quote"]["id"], "operation":str(uuid.uuid4()),
             "recipientName":"Private consignee", "recipientPhone":"03150000099"}
    def checkout(ok=(200,)):
        return j.api("customer/shops/checkout",order,buyer,ok=ok)[1]
    dispatcher.page(url+"/products/soap/availability",{"enabled":"false"},302)
    assert catalog()[store_id]["items"] == []
    j.api("customer/shops/estimate",cart,buyer,ok=(422,))
    checkout((409,))
    dispatcher.page(url+"/products/soap/availability",{"enabled":"true"},302)
    admin.page(url)
    admin.page(url+"/products/soap",dict(product,name="New soap label",price="65.00"),302)
    assert estimate()["goodsPaisa"] == 13000
    trip = checkout()
    assert trip["goodsPaisa"] == quote["goodsPaisa"] == 9090
    basket = j.api("trips/"+trip["id"]+"/basket",token=buyer)[1]
    assert basket["items"] == quote["items"] and basket["items"][0]["name"] == "Soap bar"
    orders = dispatcher.page("/admin/shop-orders?store="+store_id)
    assert trip["id"] in orders and "Soap bar" in orders and "03150000099" not in orders
    dispatcher.page(url+"/availability",{"enabled":"false"},302)
    assert store_id not in catalog()
    assert checkout() == trip
    j.api("trips/"+trip["id"],{"action":"cancel","reason":"End order test"},buyer)
    dispatcher.page(url+"/availability",{"enabled":"true"},302)
    order["quoteId"] = estimate()["quote"]["id"]
    order["operation"] = str(uuid.uuid4())
    admin.page(url)
    admin.page(url,dict(fields,lat="30.195"),302)
    checkout((409,))
    fallback = "station-demo"
    initial = catalog()[fallback]
    admin.page(root+"/"+fallback+"/import",{},302)
    assert {item["sku"] for item in catalog()[fallback]["items"]} == {item["sku"] for item in initial["items"]}
    admin.page(root+"/"+fallback+"/availability",{"enabled":"false"},302)
    assert fallback not in catalog()
    print("PASS merchant roles, shop/product creation and edits, availability, locked-price checkout, retry and private fulfilment overview")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="qr-merchants-") as folder, local_api(folder) as admin:
        check(admin)
