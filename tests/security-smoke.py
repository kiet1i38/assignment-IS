"""Repeatable live HTTP checks against the synthetic loopback application."""

import argparse
from html.parser import HTMLParser
from http.cookiejar import CookieJar
from pathlib import Path
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import HTTPCookieProcessor, HTTPRedirectHandler, Request, build_opener


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class TokenInput(HTMLParser):
    token = None

    def handle_starttag(self, tag, attrs):
        values = dict(attrs)
        if tag == "input" and values.get("name") == "__RequestVerificationToken":
            self.token = values.get("value")


class Client:
    def __init__(self, port):
        self.origin = f"http://127.0.0.1:{port}"
        self.cookies = CookieJar()
        self.opener = build_opener(NoRedirect(), HTTPCookieProcessor(self.cookies))

    def request(self, route, data=None):
        encoded = urlencode(data, doseq=True).encode() if data is not None else None
        try:
            response = self.opener.open(Request(self.origin + route, data=encoded), timeout=5)
        except HTTPError as error:
            response = error
        with response:
            return response.status, response.headers, response.read().decode()

    def token(self, route="/login"):
        status, _, body = self.request(route)
        assert status == 200, (route, status)
        parser = TokenInput()
        parser.feed(body)
        assert parser.token, route
        return parser.token

    def post(self, route, fields, token=None):
        return self.request(route, {**fields, "__RequestVerificationToken": token or self.token()})

    def login(self, username, password):
        return self.post("/login", {"username": username, "password": password})


def fixture_password():
    config = Path(__file__).resolve().parents[1] / ".env"
    for line in config.read_text(encoding="utf-8-sig").splitlines():
        key, _, value = line.partition("=")
        if key == "URS_DEMO_PASSWORD" and value:
            return value
    raise RuntimeError("Set URS_DEMO_PASSWORD in the local .env.")


def verify(port):
    password = fixture_password()
    client = Client(port)
    status, headers, health = client.request("/health")
    assert status == 200 and health == "Healthy" and headers.get("X-Request-Id")

    status, headers, _ = client.login("StudentA", password)
    assert status == 303 and headers["Location"] == "/dashboard", ("T01", status)
    status, _, dashboard = client.request("/dashboard")
    assert status == 200 and "STUDENT" in dashboard, ("T01 dashboard", status)
    print("T01 PASS — authenticated student dashboard")

    responses = []
    for username, supplied in [
        ("studenta", password + "-wrong"),
        ("disabled", password),
        ("unknown-fixture", password),
    ]:
        visitor = Client(port)
        status, _, body = visitor.login(username, supplied)
        assert status == 400 and "Sign-in failed." in body, (username, status)
        assert visitor.request("/dashboard")[0] == 302, username
        responses.append(status)
    assert responses == [400, 400, 400]
    print("T02/T03 PASS — wrong, disabled and unknown accounts have the same visible failure")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--port", type=int, default=5186)
    verify(parser.parse_args().port)
