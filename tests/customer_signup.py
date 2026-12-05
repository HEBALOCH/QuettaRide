"""Exercise customer signup, onboarding, booking and email recovery on an isolated API."""
from email import policy
from email.parser import BytesParser
from pathlib import Path
import re
import tempfile
import uuid

import journey as j
from local_api import restartable_api


def check(folder):
    auth = "auth/customer/"
    phone = "03125550123"
    login = {"phone": phone, "password": "Trip1234"}
    details = {"cnic": "12345-1234567-1", "email": "customer@example.test"}
    j.api(auth + "signup", dict(login, password="short"), ok=(400,))
    j.api(auth + "signup", dict(login, phone="123"), ok=(400,))
    session = j.api(auth + "signup", login)[1]
    token = session["accessToken"]
    assert j.api("me", token=token)[1]["needsCustomerDetails"]
    j.api(auth + "signup", dict(login, phone="+923125550123"), ok=(409,))
    j.api(auth + "login", dict(login, password="wrong-password"), ok=(401,))
    resumed = j.api(auth + "login", login)[1]
    assert resumed["accountId"] == session["accountId"]
    j.api("me", token=token, ok=(401,))
    token = resumed["accessToken"]
    assert j.api("me", token=token)[1]["needsCustomerDetails"]

    stops = j.api("places?q=", token=token)[1]
    quote = j.api("customer/quotes", {"pickup": stops[0], "destination": stops[1]}, token)[1]
    booking = {"quoteId": quote["id"], "operation": str(uuid.uuid4()), "note": ""}
    for route in ("customer/book", "customer/ride-searches"):
        j.api(route, booking, token, ok=(403,))
    j.api("customer/account-details", dict(details, cnic="123"), token, ok=(400,))
    j.api("customer/account-details", dict(details, email="invalid"), token, ok=(400,))
    j.api("customer/account-details", details, token)
    j.api("customer/account-details", details, token)
    profile = j.api("me", token=token)[1]
    assert not profile["needsCustomerDetails"] and "cnic" not in profile and "email" not in profile
    trip = j.api("customer/ride-searches", booking, token)[1]["id"]

    maildir = Path(folder) / "recovery-mail"
    j.api(auth + "recovery", {"phone": phone, "email": "other@example.test"})
    assert not list(maildir.glob("*.eml"))
    j.api(auth + "recovery", {"phone": phone, "email": details["email"]})
    message, = maildir.glob("*.eml")
    mail = BytesParser(policy=policy.default).parsebytes(message.read_bytes())
    assert mail["To"] == details["email"]
    code = re.search(r"\b\d{8}\b", mail.get_body().get_content())[0]
    reset = {"phone": phone, "code": code, "password": "Replacement123"}
    j.api(auth + "reset", dict(reset, code="invalid"), ok=(400,))
    j.api(auth + "reset", reset)
    j.api(auth + "reset", reset, ok=(400,))
    j.api("me", token=token, ok=(401,))
    j.api("auth/refresh", {"token": resumed["refreshToken"]}, ok=(401,))
    j.api(auth + "login", login, ok=(401,))
    updated = j.api(auth + "login", dict(login, password=reset["password"]))[1]
    assert updated["accountId"] == session["accountId"]
    assert j.api("active", token=updated["accessToken"])[1]["trip"]["id"] == trip
    j.api(auth + "owner-code", {"phone": phone, "email": "other@example.test", "cnic": details["cnic"]}, ok=(400,))
    j.api(auth + "owner-code", {"phone": "03120000099", "email": details["email"], "cnic": details["cnic"]}, ok=(404,))
    shown = j.api(auth + "owner-code", {"phone": phone, "email": details["email"], "cnic": details["cnic"]})[1]
    code = shown["code"]
    assert re.fullmatch(r"\d{4}", code)
    j.api(auth + "reset", {"phone": phone, "code": "0000" if code != "0000" else "1111", "password": "OwnerCode123"}, ok=(400,))
    j.api(auth + "reset", {"phone": phone, "code": code, "password": "OwnerCode123"})
    assert j.api(auth + "login", dict(login, password="OwnerCode123"))[1]["accountId"] == session["accountId"]
    j.api(auth + "reset", {"phone": phone, "code": code, "password": "OwnerCode123"}, ok=(400,))


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as directory:
        with restartable_api(directory, Development__LocalRecoveryMail="true"):
            check(directory)
    print("PASS customer signup, required details, booking, and single-use email password reset")
