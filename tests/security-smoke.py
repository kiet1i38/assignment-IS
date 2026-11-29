"""Repeatable live HTTP checks against the synthetic loopback application."""

import argparse
from copy import copy
from html.parser import HTMLParser
from http.cookiejar import CookieJar
from pathlib import Path
import subprocess
from uuid import UUID, uuid4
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

    def clone(self):
        replica = Client(int(self.origin.rsplit(":", 1)[1]))
        for cookie in self.cookies:
            replica.cookies.set_cookie(copy(cookie))
        return replica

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


def db_query(sql):
    root = Path(__file__).resolve().parents[1]
    result = subprocess.run(
        ["docker", "compose", "exec", "-T", "db", "sh", "-c",
         'PGPASSWORD="$URS_RUNTIME_PASSWORD" exec psql --no-psqlrc -h 127.0.0.1 -U urs_runtime -d university_records -v ON_ERROR_STOP=1 -qAt'],
        input=sql, text=True, capture_output=True, cwd=root, check=True,
    )
    return result.stdout.strip()


def assert_audit(headers, expected):
    request_id = UUID(headers["X-Request-Id"])
    actual = db_query(f"""
        SELECT event_type, result, (actor_user_id IS NULL), (target_id IS NULL), occurrence
        FROM urs.audit_logs WHERE request_id = '{request_id}' ORDER BY event_type;
    """)
    assert actual == expected, (expected, actual)


def verify(port):
    password = fixture_password()
    client = Client(port)
    status, headers, health = client.request("/health")
    assert status == 200 and health == "Healthy" and headers.get("X-Request-Id")

    status, headers, _ = client.login("StudentA", password)
    assert status == 303 and headers["Location"] == "/dashboard", ("T01", status)
    assert_audit(headers, "LOGIN_SUCCESS|SUCCESS|f|f|ONCE")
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
        status, headers, body = visitor.login(username, supplied)
        missing = "t" if username == "unknown-fixture" else "f"
        assert_audit(headers, f"LOGIN_FAILURE|DENIED|{missing}|{missing}|ONCE")
        assert status == 400 and "Sign-in failed." in body, (username, status)
        assert visitor.request("/dashboard")[0] == 302, username
        responses.append(status)
    assert responses == [400, 400, 400]
    print("T42 PASS — one safe failure audit event for each generic response")
    print("T02/T03 PASS — wrong, disabled and unknown accounts have the same visible failure")

    saved = client.clone()
    assert client.request("/logout", {})[0] == 403
    assert client.request("/dashboard")[0] == 200
    status, headers, _ = client.post("/logout", {}, client.token("/dashboard"))
    assert status == 303 and headers["Location"] == "/login"
    assert_audit(headers, "LOGOUT|SUCCESS|f|f|ONCE")
    assert client.request("/dashboard")[0] == 302
    assert saved.request("/dashboard")[0] == 302
    print("T04 PASS — logout revokes the previous server session")

    rotating = Client(port)
    login_token = rotating.token()
    anonymous = rotating.clone()
    assert rotating.post("/login", {"username": "studenta", "password": password}, login_token)[0] == 303
    assert anonymous.request("/dashboard")[0] == 302
    authenticated = rotating.clone()
    assert rotating.login("studenta", password)[0] == 303
    assert authenticated.request("/dashboard")[0] == 302
    assert rotating.request("/dashboard")[0] == 200
    print("T26 PASS — pre-login and previous authenticated references are unusable")

    multi = Client(port)
    status, headers, _ = multi.login("multi", password)
    assert status == 303 and headers["Location"] == "/auth/role"
    assert multi.request("/dashboard")[0] == 302
    old_role = multi.clone()
    assert multi.post("/auth/role", {"role": "REGISTRAR"}, multi.token("/auth/role"))[0] == 403
    assert multi.post("/auth/role", {"role": "LECTURER"}, multi.token("/auth/role"))[0] == 303
    assert "LECTURER" in multi.request("/dashboard")[2]
    assert old_role.request("/dashboard")[0] == 302
    print("Role selection PASS — verifies membership and rotates the session")


def verify_admin(port):
    password = fixture_password()
    admin = Client(port)
    assert admin.login("admina", password)[0] == 303
    token = admin.token("/admin/users")
    username = "test-" + uuid4().hex
    status, headers, _ = admin.post("/admin/users", {
        "username": username, "password": password, "roles": ["STUDENT", "LECTURER"],
    }, token)
    assert status == 303, ("T39 create", status)
    assert_audit(headers, "ROLE_ASSIGNED|SUCCESS|f|f|LECTURER\n"
                          "ROLE_ASSIGNED|SUCCESS|f|f|STUDENT\nUSER_CREATED|SUCCESS|f|f|ONCE")
    row = db_query(f"SELECT id, password_hash LIKE 'AQAAAA%' FROM urs.users WHERE username = '{username}';")
    raw_id, hash_format = row.split("|")
    target = UUID(raw_id)
    assert hash_format == "t"
    print("T05 PASS — account creation persists only a framework password hash")

    status, headers, _ = admin.post(f"/admin/users/{target}/roles/add", {"role": "REGISTRAR"}, token)
    assert status == 303, ("T16", status)
    assert_audit(headers, "ROLE_ASSIGNED|SUCCESS|f|f|REGISTRAR")
    assert db_query(f"SELECT count(*) FROM urs.user_roles WHERE user_id = '{target}' AND role_code = 'REGISTRAR';") == "1"
    print("T16 PASS — role assignment changed PostgreSQL and recorded audit")

    blocked = admin.post("/admin/users/00000000-0000-4000-8000-000000000007/roles/add",
                         {"role": "LECTURER"}, token)
    assert blocked[0] == 403
    assert db_query("SELECT count(*) FROM urs.user_roles WHERE user_id = '00000000-0000-4000-8000-000000000007';") == "1"
    print("T27 self-grant PASS — the administrator remains unchanged")

    target_client = Client(port)
    assert target_client.login(username, password)[0] == 303
    assert target_client.post("/auth/role", {"role": "STUDENT"}, target_client.token("/auth/role"))[0] == 303
    replay = target_client.clone()
    status, headers, _ = admin.post(f"/admin/users/{target}/disable", {}, token)
    assert status == 303
    assert_audit(headers, "USER_DISABLED|SUCCESS|f|f|ONCE")
    assert replay.request("/dashboard")[0] == 302 and target_client.login(username, password)[0] == 400
    assert db_query(f"SELECT count(*) FROM urs.sessions WHERE user_id = '{target}';") == "0"
    print("T24/T39 PASS — disabling revoked the stored session and blocked sign-in")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--port", type=int, default=5186)
    parser.add_argument("--admin", action="store_true")
    args = parser.parse_args()
    verify(args.port)
    if args.admin:
        verify_admin(args.port)
