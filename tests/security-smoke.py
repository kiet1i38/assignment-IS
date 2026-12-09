"""Repeatable live HTTP checks against the synthetic loopback application."""

import argparse
from decimal import Decimal
import re
from copy import copy
from concurrent.futures import ThreadPoolExecutor
from threading import Barrier
from html.parser import HTMLParser
from http.cookiejar import CookieJar
from uuid import UUID, uuid4

from test_env import db_query, fixture_setting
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
    return fixture_setting("URS_DEMO_PASSWORD")


def assert_audit(headers, expected):
    request_id = UUID(headers["X-Request-Id"])
    actual = db_query(f"""
        SELECT event_type, result, (actor_user_id IS NULL), (target_id IS NULL), occurrence
        FROM urs.audit_logs WHERE request_id = '{request_id}' ORDER BY event_type, occurrence;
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


def fixture_id(number):
    return UUID(f"00000000-0000-4000-8000-{number:012}")


def sign_in(port, username, password, role=None):
    client = Client(port)
    assert client.login(username, password)[0] == 303, username
    if role:
        assert client.post("/auth/role", {"role": role}, client.token("/auth/role"))[0] == 303
    return client


def create_fixture_account(port, role):
    password = fixture_password()
    admin = sign_in(port, "admina", password)
    username = "test-" + uuid4().hex
    status, _, _ = admin.post("/admin/users", {
        "username": username, "password": password, "roles": [role],
    }, admin.token("/admin/users"))
    assert status == 303
    return UUID(db_query(f"SELECT id FROM urs.users WHERE username = '{username}';")), username


def verify_records(port):
    password = fixture_password()
    student = sign_in(port, "studenta", password)
    own, foreign = fixture_id(101), fixture_id(102)
    status, headers, _ = student.request("/students/me")
    assert status == 302 and headers["Location"] == f"/students/{own}"
    assert "Synthetic Student A" in student.request(f"/students/{own}")[2]
    assert "COURSE-A" in student.request(f"/students/{own}/grades")[2]
    assert "COURSE-C" in student.request(f"/students/{own}/enrollments")[2]
    for suffix in ("", "/grades", "/enrollments"):
        status, headers, body = student.request(f"/students/{foreign}{suffix}")
        assert status == 404 and "Synthetic Student B" not in body and "COURSE-B" not in body
        assert_audit(headers, "RECORD_ACCESS_REJECTED|DENIED|f|f|ONCE")
    course_list = student.request("/courses")[2]
    assert "COURSE-A" in course_list and "COURSE-C" in course_list and "COURSE-B" not in course_list
    assert student.request("/students")[0] == 403
    print("T06/T07/T45/T46 PASS — own profile, enrollments and grades stay scoped")

    token = student.token(f"/students/{own}")
    version = db_query(f"SELECT version FROM urs.student_profiles WHERE id = '{own}';")
    details = {"version": version, "email": "student.a@example.invalid", "phone": "0000000001", "address": "Fixture A"}
    assert student.post(f"/students/{own}/contact", {**details, "studentCode": "bad"}, token)[0] == 400
    assert db_query(f"SELECT version FROM urs.student_profiles WHERE id = '{own}';") == version
    assert student.post(f"/students/{own}/contact", details, token)[0] == 303
    assert db_query(f"SELECT student_code, address, version FROM urs.student_profiles WHERE id = '{own}';") == f"SYN-A|Fixture A|{int(version)+1}"
    print("T32/T33 PASS — allowlisted contact fields update and overposting fails")

    registrar = sign_in(port, "registrar", password)
    user_id, _ = create_fixture_account(port, "STUDENT")
    registration = {"userId": str(user_id), "studentCode": "T" + uuid4().hex[:20],
                    "fullName": "Synthetic QA Student", "email": "qa@example.invalid"}
    token = registrar.token("/students")
    status, headers, _ = registrar.post("/students", registration, token)
    assert status == 303, ("T34 create", status)
    profile = UUID(headers["Location"].rsplit("/", 1)[1])
    assert registrar.post(f"/students/{profile}/update", {
        "version": 0, "fullName": "Updated QA Student", "email": "qa@example.invalid",
    }, token)[0] == 303
    assert db_query(f"SELECT full_name FROM urs.student_profiles WHERE id = '{profile}';") == "Updated QA Student"
    course = fixture_id(201)
    assert registrar.post("/enrollments", {"studentId": str(profile), "courseId": str(course)}, token)[0] == 303
    assert registrar.post("/enrollments", {"studentId": str(profile), "courseId": str(course)}, token)[0] == 409
    assert db_query(f"SELECT status FROM urs.enrollments WHERE student_id = '{profile}' AND course_id = '{course}';") == "ACTIVE"
    print("T12/T34 PASS — registrar creates and updates a student, then adds a unique enrollment")


def grade_snapshot(enrollment):
    return db_query(f"SELECT score, version, updated_by FROM urs.grades WHERE enrollment_id = '{enrollment}';")


def create_fixture_profile(port, registrar):
    user_id, _ = create_fixture_account(port, "STUDENT")
    token = registrar.token("/students")
    status, headers, _ = registrar.post("/students", {
        "userId": str(user_id), "studentCode": "T" + uuid4().hex[:20], "fullName": "Synthetic Mixed Student",
    }, token)
    assert status == 303
    return UUID(headers["Location"].rsplit("/", 1)[1])


def add_enrollment(registrar, profile, course):
    status, _, _ = registrar.post("/enrollments", {"studentId": str(profile), "courseId": str(course)},
                                   registrar.token(f"/students/{profile}"))
    assert status == 303
    return UUID(db_query(f"SELECT id FROM urs.enrollments WHERE student_id = '{profile}' AND course_id = '{course}';"))


def grade_post(client, enrollment, score, token, version=None):
    fields = {"score": score}
    action = "create" if version is None else "update"
    if version is not None:
        fields["version"] = version
    return client.post(f"/enrollments/{enrollment}/grade/{action}", fields, token)


def verify_grades(port):
    password = fixture_password()
    lecturer = sign_in(port, "lecturera", password)
    registrar = sign_in(port, "registrar", password)
    student = sign_in(port, "studenta", password)
    course_a, course_b = fixture_id(201), fixture_id(202)
    first, other = fixture_id(301), fixture_id(302)
    allowed = lecturer.request(f"/courses/{course_a}/roster")
    assert allowed[0] == 200 and "Synthetic Student A" in allowed[2] and "Synthetic Student B" not in allowed[2]
    other_lecturer = sign_in(port, "lecturerb", password)
    other_roster = other_lecturer.request(f"/courses/{course_b}/roster")
    assert other_roster[0] == 200 and "Synthetic Student B" in other_roster[2]
    names_a = ("SYN-A02", "SYN-A03", "SYN-A04")
    names_b = ("SYN-B02", "SYN-B03", "SYN-B04")
    assert all(code in allowed[2] and code not in other_roster[2] for code in names_a)
    assert all(code in other_roster[2] and code not in allowed[2] for code in names_b)
    print("T09 PASS — lecturer sees the assigned roster")
    token = lecturer.token(f"/courses/{course_a}/roster")
    before = grade_snapshot(first).split("|")
    status, headers, _ = grade_post(lecturer, first, "8.25", token, before[1])
    assert status == 303
    assert_audit(headers, "GRADE_UPDATED|SUCCESS|f|f|ONCE")
    after = grade_snapshot(first)
    assert after == f"8.25|{int(before[1])+1}|{fixture_id(3)}"
    print("T10 PASS — scoped grade and audit committed")

    foreign = grade_snapshot(other)
    status, headers, body = grade_post(lecturer, other, "1.00", token, foreign.split("|")[1])
    assert status == 404 and "COURSE-B" not in body and grade_snapshot(other) == foreign
    assert_audit(headers, "GRADE_WRITE_REJECTED|DENIED|f|f|ONCE\nRECORD_ACCESS_REJECTED|DENIED|f|f|ONCE")
    print("T11 PASS — foreign-course grade denied with unchanged database row")

    current_version = after.split("|")[1]
    for denied in (student, registrar):
        status, headers, _ = grade_post(denied, first, "9.00", denied.token("/dashboard"), current_version)
        assert status == 403 and grade_snapshot(first) == after
        assert_audit(headers, "GRADE_WRITE_REJECTED|DENIED|f|f|ONCE")
    grade_status, _, grade_page = registrar.request(f"/students/{fixture_id(101)}/grades")
    displayed = re.search(r"<tr><td>COURSE-A</td><td>([0-9]+[.,][0-9]+)</td></tr>", grade_page)
    assert grade_status == 200 and displayed, (grade_status, "Missing COURSE-A grade row")
    assert Decimal(displayed.group(1).replace(",", ".")) == Decimal("8.25"), displayed.group(1)
    assert grade_post(registrar, first, "9.00", registrar.token("/dashboard"))[0] == 403
    assert grade_snapshot(first) == after
    print("T08/T13/T40 PASS — student and registrar cannot write grades; registrar can read")

    for route in (f"/courses/{course_b}/roster", f"/students/{fixture_id(102)}/grades"):
        status, headers, _ = lecturer.request(route)
        assert status == 404
        assert_audit(headers, "RECORD_ACCESS_REJECTED|DENIED|f|f|ONCE")
    print("T41 PASS — foreign course roster and exclusive student are denied")

    mixed_student = create_fixture_profile(port, registrar)
    enrolled_a = add_enrollment(registrar, mixed_student, course_a)
    enrolled_b = add_enrollment(registrar, mixed_student, course_b)
    status, headers, _ = grade_post(lecturer, enrolled_a, "7.25", token)
    assert status == 303
    assert_audit(headers, "GRADE_CREATED|SUCCESS|f|f|ONCE")
    assert grade_post(lecturer, enrolled_a, "7.25", token)[0] == 409
    assert grade_snapshot(enrolled_a) == f"7.25|0|{fixture_id(3)}"
    print("T38 PASS — assigned lecturer creates exactly one grade")

    lecturer_b = sign_in(port, "lecturerb", password)
    assert grade_post(lecturer_b, enrolled_b, "9.75", lecturer_b.token("/dashboard"))[0] == 303
    for suffix in ("enrollments", "grades"):
        status, _, body = lecturer.request(f"/students/{mixed_student}/{suffix}")
        assert status == 200 and "COURSE-A" in body and "COURSE-B" not in body and "9.75" not in body
    mixed_foreign = grade_snapshot(enrolled_b)
    assert grade_post(lecturer, enrolled_b, "2.00", token, 0)[0] == 404
    assert grade_snapshot(enrolled_b) == mixed_foreign
    print("T48 PASS — mixed-course rows are filtered independently")

    assert grade_post(lecturer, enrolled_a, "8.00", token, 4)[0] == 409
    assert grade_post(lecturer, uuid4(), "8.00", token, 0)[0] == 404
    status_route = f"/enrollments/{enrolled_a}/status"
    registrar_token = registrar.token(f"/students/{mixed_student}/enrollments")
    assert registrar.post(status_route, {"status": "WITHDRAWN", "version": 0}, registrar_token)[0] == 303
    assert registrar.post(status_route, {"status": "ACTIVE", "version": 0}, registrar_token)[0] == 409
    assert registrar.post(status_route, {"status": "ACTIVE", "version": 1, "courseId": str(course_b)}, registrar_token)[0] == 400
    assert grade_post(lecturer, enrolled_a, "8.00", token, 0)[0] == 409
    assert grade_snapshot(enrolled_a) == f"7.25|0|{fixture_id(3)}"
    assert "WITHDRAWN" in registrar.request(f"/students/{mixed_student}/enrollments")[2]
    assert registrar.post("/enrollments", {"studentId": str(mixed_student), "courseId": str(course_a)}, registrar_token)[0] == 409
    print("T28/T43 PASS — stale, missing and withdrawn states leave grade history intact")


def verify_auditor(port):
    password = fixture_password()
    auditor = sign_in(port, "auditor", password)
    student = sign_in(port, "studenta", password)
    status, _, body = auditor.request("/audit/logs?type=LOGIN_SUCCESS&result=SUCCESS&size=1")
    assert status == 200 and "LOGIN_SUCCESS" in body and "AUTHENTICATED" in body
    assert password not in body and "password_hash" not in body
    assert auditor.request("/audit/logs?size=101")[0] == 400
    assert student.request("/audit/logs")[0] == 403
    print("T14 PASS — auditor reads a filtered, bounded view of real events")

    status, _, policy = auditor.request("/audit/policy")
    assert status == 200 and "Enabled memberships" in policy and "SYSTEM_ADMINISTRATOR" in policy
    grade_policy = re.search(r'<tr data-operation="grade-write">(.*?)</tr>', policy, re.DOTALL)
    assert grade_policy, "Missing read-only grade permissions"
    assert re.findall(r"<td>(.*?)</td>", grade_policy.group(1)) == [
        "Deny", "Assigned course, active enrollment", "Deny", "Deny", "Deny",
    ], grade_policy.group(1)
    assert all(action == "/logout" for action in re.findall(r'<form[^>]*action="([^"]+)"', policy)), \
        "Auditor policy must expose only the shared logout form"
    assert auditor.request("/admin/users")[0] == 403
    profile = fixture_id(101)
    before = db_query(f"SELECT version, full_name FROM urs.student_profiles WHERE id = '{profile}';")
    assert auditor.post(f"/students/{profile}/update", {
        "fullName": "Unauthorized fixture name", "version": before.split("|")[0],
    }, auditor.token("/audit/policy"))[0] == 403
    assert db_query(f"SELECT version, full_name FROM urs.student_profiles WHERE id = '{profile}';") == before
    print("T15/T35 PASS — policy is visible and academic or account writes are denied")

    admin = sign_in(port, "admina", password)
    target, _ = create_fixture_account(port, "STUDENT")
    status, headers, _ = admin.post(f"/admin/users/{target}/roles/remove",
        {"role": "STUDENT"}, admin.token("/admin/users"))
    assert status == 303
    assert_audit(headers, "ROLE_REMOVED|SUCCESS|f|f|ONCE")


def overlap(first, second):
    barrier = Barrier(2)

    def synchronized(operation):
        barrier.wait(timeout=5)
        return operation()

    with ThreadPoolExecutor(max_workers=2) as executor:
        left = executor.submit(synchronized, first)
        right = executor.submit(synchronized, second)
        return left.result(), right.result()


def verify_extended_authorization(port):
    password = fixture_password()
    registrar = sign_in(port, "registrar", password)
    lecturer = sign_in(port, "lecturera", password)
    profile = create_fixture_profile(port, registrar)
    enrollment = add_enrollment(registrar, profile, fixture_id(201))
    lecturer_token = lecturer.token("/dashboard")
    registrar_token = registrar.token(f"/students/{profile}/enrollments")
    assert grade_post(lecturer, enrollment, "7.00", lecturer_token)[0] == 303
    grade, withdraw = overlap(
        lambda: grade_post(lecturer, enrollment, "7.25", lecturer_token, 0),
        lambda: registrar.post(f"/enrollments/{enrollment}/status",
                                {"status": "WITHDRAWN", "version": 0}, registrar_token),
    )
    assert withdraw[0] == 303 and grade[0] in (303, 409)
    expected = f"7.25|1|{fixture_id(3)}" if grade[0] == 303 else f"7.00|0|{fixture_id(3)}"
    assert grade_snapshot(enrollment) == expected
    assert grade_post(lecturer, enrollment, "8.25", lecturer_token, expected.split("|")[1])[0] == 409
    assert grade_snapshot(enrollment) == expected
    print(f"T44 enrollment race PASS — withdrawal committed and later writes were denied (grade {grade[0]})")

    grade_other = fixture_id(302)
    second_lecturer = sign_in(port, "lecturerb", password)
    admin = sign_in(port, "admina", password)
    second_token = second_lecturer.token("/dashboard")
    admin_token = admin.token("/admin/users")
    before = grade_snapshot(grade_other)
    result, disabled = overlap(
        lambda: grade_post(second_lecturer, grade_other, "7.25", second_token, before.split("|")[1]),
        lambda: admin.post(f"/admin/users/{fixture_id(4)}/disable", {}, admin_token),
    )
    assert disabled[0] == 303 and result[0] in (303, 401, 403)
    actual = grade_snapshot(grade_other)
    if result[0] == 303:
        assert actual == f"7.25|{int(before.split('|')[1])+1}|{fixture_id(4)}"
        assert_audit(result[1], "GRADE_UPDATED|SUCCESS|f|f|ONCE")
        update_id = UUID(result[1]["X-Request-Id"])
        disable_id = UUID(disabled[1]["X-Request-Id"])
        assert db_query(f"""
            SELECT (SELECT occurred_at FROM urs.audit_logs WHERE request_id = '{update_id}')
                <= (SELECT occurred_at FROM urs.audit_logs WHERE request_id = '{disable_id}');
        """) == "t"
    else:
        assert actual == before
    assert second_lecturer.request("/dashboard")[0] == 302
    assert grade_post(second_lecturer, grade_other, "8.25", second_token, actual.split("|")[1])[0] == 401
    assert grade_snapshot(grade_other) == actual
    print(f"T44 disable race PASS — disabled session cannot write later (grade {result[0]})")

    admin_b = sign_in(port, "adminb", password)
    second_admin_token = admin_b.token("/admin/users")
    role = {"role": "SYSTEM_ADMINISTRATOR"}
    administrator_count = """
        SELECT count(*) FROM urs.users users JOIN urs.user_roles roles ON users.id = roles.user_id
        WHERE users.enabled AND roles.role_code = 'SYSTEM_ADMINISTRATOR';
    """
    assert admin.post(f"/admin/users/{fixture_id(10)}/roles/remove", role, admin_token)[0] == 303
    assert db_query(administrator_count) == "2"
    from_a, from_b = overlap(
        lambda: admin.post(f"/admin/users/{fixture_id(8)}/roles/remove", role, admin_token),
        lambda: admin_b.post(f"/admin/users/{fixture_id(7)}/roles/remove", role, second_admin_token),
    )
    assert sorted((from_a[0], from_b[0])) == [303, 403]
    assert db_query(administrator_count) == "1"
    winner, winner_token, winner_id = (admin, admin_token, 7) if from_a[0] == 303 else (
        admin_b, second_admin_token, 8)
    assert winner.post(f"/admin/users/{fixture_id(winner_id)}/disable", {}, winner_token)[0] == 403
    assert winner.post(f"/admin/users/{fixture_id(winner_id)}/roles/remove", role, winner_token)[0] == 403
    assert db_query(administrator_count) == "1"
    print("T27 PASS — self-grant and removal or disable of the last active administrator were denied")
    print("T44 PASS — competing grade and authorization requests serialized; one administrator remained")
    print("T47 PASS — all five scopes and the registrar enrollment navigation were verified")


def verify_integrated(port):
    password = fixture_password()
    student_grade = f"/students/{fixture_id(101)}/grades"
    course = fixture_id(201)
    enrollment = fixture_id(301)
    admin = sign_in(port, "admina", password)
    for route, target_type, target in (
        (f"/students/{fixture_id(101)}", "STUDENT", fixture_id(101)),
        (f"/students/{fixture_id(101)}/enrollments", "STUDENT", fixture_id(101)),
        (student_grade, "STUDENT", fixture_id(101)),
        (f"/courses/{course}/roster", "COURSE", course),
    ):
        status, headers, _ = admin.request(route)
        assert status == 403
        assert_audit(headers, "RECORD_ACCESS_REJECTED|DENIED|f|f|ONCE")
        request_id = UUID(headers["X-Request-Id"])
        event = db_query(f"""
            SELECT actor_user_id, active_role, target_type, target_id, detail_code
            FROM urs.audit_logs WHERE request_id = '{request_id}';
        """)
        assert event == f"{fixture_id(7)}|SYSTEM_ADMINISTRATOR|{target_type}|{target}|ROLE_DENIED", event
    print("T17 PASS — administrator-only record reads are denied and audited exactly once")

    multi = sign_in(port, "multi", password, "SYSTEM_ADMINISTRATOR")
    assert multi.request(student_grade)[0] == 403
    assert multi.post("/auth/role", {"role": "LECTURER"}, multi.token("/auth/role"))[0] == 303
    assert multi.request(student_grade)[0] == 200
    token = multi.token(f"/courses/{course}/roster")
    print("T23 PASS — separately assigned lecturer role gives scoped grade access")

    slots = {}
    for username in ("studenta", "lecturera", "registrar", "auditor", "admina"):
        member = sign_in(port, username, password)
        status, _, courses = member.request("/courses")
        slots[username] = (status, member.request("/students")[0], courses)
    assert slots["studenta"][:2] == (200, 403) and "COURSE-B" not in slots["studenta"][2]
    assert slots["lecturera"][:2] == (200, 403) and "COURSE-B" not in slots["lecturera"][2]
    assert slots["registrar"][:2] == (200, 200) and "COURSE-B" in slots["registrar"][2]
    assert slots["auditor"][:2] == slots["admina"][:2] == (403, 403)
    print("T47 scope PASS — course and student navigation respects all five roles")

    path = f"/admin/users/{fixture_id(10)}/roles"
    admin_token = admin.token("/admin/users")
    initial = grade_snapshot(enrollment)
    restored = False
    assert admin.post(path + "/remove", {"role": "LECTURER"}, admin_token)[0] == 303
    try:
        status, headers, _ = grade_post(multi, enrollment, "8.75", token, initial.split("|")[1])
        assert status == 403 and grade_snapshot(enrollment) == initial
        assert_audit(headers, "GRADE_WRITE_REJECTED|DENIED|f|f|ONCE")
        assert multi.post("/auth/role", {"role": "LECTURER"}, multi.token("/auth/role"))[0] == 403
        assert admin.post(path + "/add", {"role": "LECTURER"}, admin_token)[0] == 303
        restored = True
        assert multi.request(student_grade)[0] == 403
        assert multi.post("/auth/role", {"role": "SYSTEM_ADMINISTRATOR"}, multi.token("/auth/role"))[0] == 303
    finally:
        if not restored:
            assert admin.post(path + "/add", {"role": "LECTURER"}, admin_token)[0] == 303
    print("T36 PASS — revocation clears active selection and re-grant requires a new selection")

    multi = sign_in(port, "multi", password, "LECTURER")
    token = multi.token(f"/courses/{course}/roster")
    initial = grade_snapshot(enrollment)
    barrier = Barrier(2)

    def competing_action(operation):
        barrier.wait(timeout=5)
        return operation()

    try:
        with ThreadPoolExecutor(max_workers=2) as executor:
            grade_job = executor.submit(competing_action, lambda: grade_post(
                multi, enrollment, "8.50", token, initial.split("|")[1]))
            revoke_job = executor.submit(competing_action, lambda: admin.post(path + "/remove",
                {"role": "LECTURER"}, admin_token))
            grade_status, grade_headers, _ = grade_job.result()
            revoked, revoke_headers, _ = revoke_job.result()
        assert revoked == 303 and grade_status in (303, 403)
        current = grade_snapshot(enrollment)
        if grade_status == 303:
            assert current == f"8.50|{int(initial.split('|')[1])+1}|{fixture_id(10)}"
            grade_request = UUID(grade_headers["X-Request-Id"])
            revoke_request = UUID(revoke_headers["X-Request-Id"])
            assert db_query(f"""
                SELECT grade.occurred_at <= revoke.occurred_at
                FROM urs.audit_logs grade CROSS JOIN urs.audit_logs revoke
                WHERE grade.request_id = '{grade_request}' AND grade.event_type = 'GRADE_UPDATED'
                  AND revoke.request_id = '{revoke_request}' AND revoke.event_type = 'ROLE_REMOVED';
            """) == "t"
        else:
            assert current == initial
        assert grade_post(multi, enrollment, "8.75", token, current.split("|")[1])[0] == 403
        assert grade_snapshot(enrollment) == current
    finally:
        assert admin.post(path + "/add", {"role": "LECTURER"}, admin_token)[0] == 303
    print(f"T44 role race PASS — overlapping PostgreSQL requests committed a legal order (grade {grade_status})")

    kinds = set(db_query("SELECT DISTINCT event_type FROM urs.audit_logs;").splitlines())
    assert kinds == {
        "LOGIN_SUCCESS", "LOGIN_FAILURE", "LOGOUT", "USER_CREATED", "USER_DISABLED",
        "ROLE_ASSIGNED", "ROLE_REMOVED", "GRADE_CREATED", "GRADE_UPDATED",
        "GRADE_WRITE_REJECTED", "RECORD_ACCESS_REJECTED",
    }
    print("T37 event coverage PASS — all eleven event kinds are present")


def verify_input_and_audit(port):
    from test_env import require_isolated_fixture
    require_isolated_fixture()

    password = fixture_password()
    probe = Client(port)
    status, _, body = probe.login("quoted'name", password)
    assert status == 400 and "Sign-in failed." in body and "Postgres" not in body
    assert probe.request("/dashboard")[0] == 302 and probe.request("/health")[0] == 200
    print("T18 PASS — quote-containing input did not authenticate or expose a database error")

    lecturer = sign_in(port, "lecturera", password)
    student = sign_in(port, "studenta", password)
    auditor = sign_in(port, "auditor", password)
    enrollment = fixture_id(301)
    before = grade_snapshot(enrollment)
    version = before.split("|")[1]
    lecturer_token = lecturer.token("/dashboard")
    status, headers, _ = grade_post(student, enrollment, "8.00", student.token("/dashboard"), version)
    assert status == 403 and grade_snapshot(enrollment) == before
    assert_audit(headers, "GRADE_WRITE_REJECTED|DENIED|f|f|ONCE")
    audit_page = auditor.request("/audit/logs?type=GRADE_WRITE_REJECTED&result=DENIED")
    assert audit_page[0] == 200 and headers["X-Request-Id"] in audit_page[2] and password not in audit_page[2]
    no_session = Client(port)
    status, headers, _ = no_session.request(f"/enrollments/{enrollment}/grade/update",
                                            {"score": "8.00", "version": version})
    assert status == 401 and grade_snapshot(enrollment) == before
    assert_audit(headers, "GRADE_WRITE_REJECTED|DENIED|t|f|ONCE")
    print("T20 PASS — authenticated denial and unauthenticated challenge each record one safe event")

    for score in ("-1", "10.01", "7.001", "not-a-score"):
        status, headers, _ = grade_post(lecturer, enrollment, score, lecturer_token, version)
        assert status == 400 and grade_snapshot(enrollment) == before, score
        assert_audit(headers, "GRADE_WRITE_REJECTED|DENIED|f|f|ONCE")
    route = f"/enrollments/{enrollment}/grade/update"
    assert lecturer.post(route, {"score": "8.00", "version": version, "updatedBy": str(fixture_id(7))},
                         lecturer_token)[0] == 400
    assert grade_snapshot(enrollment) == before
    print("T21 PASS — the score range, decimal scale and allowlisted fields are enforced")

    for form in ({"score": "8.00", "version": version},
                 {"score": "8.00", "version": version, "__RequestVerificationToken": "invalid"}):
        status, headers, _ = lecturer.request(route, form)
        assert status == 403 and grade_snapshot(enrollment) == before
        assert_audit(headers, "GRADE_WRITE_REJECTED|DENIED|f|f|ONCE")
    print("T25 PASS — valid authenticated writes require a valid antiforgery token")

    audit_count = db_query("SELECT count(*) FROM urs.audit_logs;")
    db_query("""
        DO $$ BEGIN
            BEGIN
                UPDATE urs.audit_logs SET detail_code = detail_code WHERE false;
                RAISE EXCEPTION 'Unexpected runtime audit UPDATE privilege';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
            BEGIN
                DELETE FROM urs.audit_logs WHERE false;
                RAISE EXCEPTION 'Unexpected runtime audit DELETE privilege';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
            BEGIN
                TRUNCATE TABLE urs.audit_logs;
                RAISE EXCEPTION 'Unexpected runtime audit TRUNCATE privilege';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        END $$;
    """)
    assert db_query("SELECT count(*) FROM urs.audit_logs;") == audit_count
    print("T22 PASS — PostgreSQL denied real UPDATE, DELETE and TRUNCATE commands")

    db_query("""
        DO $$ BEGIN
            BEGIN
                CREATE TABLE urs.privilege_test_marker (id integer);
                RAISE EXCEPTION 'Unexpected runtime DDL privilege';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
            BEGIN
                DELETE FROM urs.grades WHERE false;
                RAISE EXCEPTION 'Unexpected runtime grade DELETE privilege';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        END $$;
    """)
    status, _, response = lecturer.post(route, {"score": "bad", "version": version}, lecturer_token)
    assert status == 400 and "Reference:" in response
    assert all(value not in response for value in ("SELECT ", "stack trace", "Password=", password))
    print("T30 PASS — runtime DDL and grade delete were denied, and validation errors expose only a reference")

    db_query("""
        CREATE FUNCTION urs.reject_fixture_audit() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'Deliberate rollback fixture';
        END;
        $$;
        CREATE CONSTRAINT TRIGGER reject_fixture_audit
        AFTER INSERT ON urs.audit_logs
        DEFERRABLE INITIALLY DEFERRED
        FOR EACH ROW WHEN (NEW.event_type = 'GRADE_UPDATED')
        EXECUTE FUNCTION urs.reject_fixture_audit();
    """, migrator=True)
    try:
        status, headers, response = grade_post(lecturer, enrollment, "3.75", lecturer_token, version)
        assert status == 500 and "Reference:" in response and "Deliberate rollback fixture" not in response
        assert grade_snapshot(enrollment) == before
        request = UUID(headers["X-Request-Id"])
        assert db_query(f"SELECT count(*) FROM urs.audit_logs WHERE request_id = '{request}';") == "0"
    finally:
        db_query("""
            DROP TRIGGER reject_fixture_audit ON urs.audit_logs;
            DROP FUNCTION urs.reject_fixture_audit();
        """, migrator=True)
    print("T31 PASS — a deferred audit failure rolled back the grade transaction")

    audit_summary = db_query("""
        SELECT count(DISTINCT event_type),
               count(*) FILTER (WHERE detail_code !~ '^[A-Z0-9_]+$' OR occurred_at IS NULL OR result IS NULL),
               count(*) FILTER (WHERE event_type = 'LOGIN_FAILURE' AND actor_user_id IS NULL AND target_id IS NULL)
        FROM urs.audit_logs;
    """).split("|")
    assert audit_summary[0:2] == ["11", "0"] and int(audit_summary[2]) > 0
    result = db_query("""
        BEGIN;
        WITH original AS (
            SELECT * FROM urs.audit_logs WHERE event_type = 'LOGIN_FAILURE' AND actor_user_id IS NULL
            ORDER BY occurred_at DESC LIMIT 1
        ), duplicate AS (
            INSERT INTO urs.audit_logs
              (id, occurred_at, actor_user_id, active_role, event_type, target_type, target_id,
               result, detail_code, request_id, occurrence)
            SELECT gen_random_uuid(), now(), actor_user_id, active_role, event_type, target_type,
                   target_id, result, 'SECOND_REPORT', request_id, occurrence FROM original
            ON CONFLICT (request_id,event_type,occurrence) DO NOTHING RETURNING id
        )
        SELECT count(*) FROM duplicate;
        ROLLBACK;
    """)
    assert result == "0"
    print("T37 PASS — eleven kinds, safe fields, null target deduplication and exact per-request event counts")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--port", type=int, default=5186)
    parser.add_argument("--admin", action="store_true")
    parser.add_argument("--records", action="store_true")
    parser.add_argument("--grades", action="store_true")
    parser.add_argument("--auditor", action="store_true")
    parser.add_argument("--integrated", action="store_true")
    parser.add_argument("--races", action="store_true")
    parser.add_argument("--inputs", action="store_true")
    args = parser.parse_args()
    verify(args.port)
    if args.admin:
        verify_admin(args.port)
    if args.records:
        verify_records(args.port)
    if args.grades:
        verify_grades(args.port)
    if args.auditor:
        verify_auditor(args.port)
    if args.integrated:
        verify_integrated(args.port)
    if args.races:
        if not args.records or not args.integrated:
            parser.error("--races requires --records and --integrated")
        from test_env import require_isolated_fixture
        require_isolated_fixture()
        verify_extended_authorization(args.port)
    if args.inputs:
        verify_input_and_audit(args.port)
