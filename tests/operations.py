import urllib.parse
from http.cookies import SimpleCookie
from html.parser import HTMLParser


class Forms(HTMLParser):
    """Collect fields from the actual form, independent of attribute order and quoting."""
    def __init__(self, page):
        super().__init__()
        self.forms = []
        self.current = None
        self.feed(page)

    def handle_starttag(self, tag, attrs):
        values = dict(attrs)
        if tag == "form":
            self.current = {}
            self.forms.append((values.get("action", ""), self.current))
        elif tag == "input" and self.current is not None and "name" in values:
            self.current[values["name"]] = values.get("value", "")

    def handle_endtag(self, tag):
        if tag == "form":
            self.current = None

    def fields(self, action):
        matches = [fields for path, fields in self.forms if path == action]
        assert len(matches) == 1, (action, len(matches))
        return matches[0]


class Operator:
    def __init__(self, send):
        self.send = send
        self.cookies = {}
        self.token = None

    def page(self, path, values=None, expected=200):
        headers = {"Cookie": "; ".join(k + "=" + v for k,v in self.cookies.items())}
        body = None
        if values is not None:
            headers["Content-Type"] = "application/x-www-form-urlencoded"
            body = urllib.parse.urlencode(dict(values, __RequestVerificationToken=self.token or ""))
        status, result, cookies = self.send(path, body, headers)
        assert status == expected, (path, status, result[:180])
        for cookie in cookies:
            parsed = SimpleCookie()
            parsed.load(cookie)
            self.cookies.update({k:v.value for k,v in parsed.items()})
        if "<form" in result:
            for _, fields in Forms(result).forms:
                if "__RequestVerificationToken" in fields:
                    self.token = fields["__RequestVerificationToken"]
                    break
        return result

    def login(self, name, password):
        self.page("/admin/login")
        self.page("/admin/login", {"user":name, "password":password}, 302)
        return self.page("/admin")
