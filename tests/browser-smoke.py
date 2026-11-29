"""Verify persisted literal markup in a real Chromium browser on localhost."""

import argparse
from playwright.sync_api import expect, sync_playwright

from test_env import db_query, fixture_setting


def verify(port):
    origin = f"http://127.0.0.1:{port}"
    marker = '<script type="application/json" id="address-probe">"literal fixture"</script> & example'
    with sync_playwright() as runner:
        browser = runner.chromium.launch()
        page = browser.new_page()
        page.goto(origin + "/login")
        page.get_by_label("Username").fill("studenta")
        page.get_by_label("Password").fill(fixture_setting("URS_DEMO_PASSWORD"))
        page.get_by_role("button", name="Sign in").click()
        page.get_by_role("link", name="My student record").click()
        editor = page.get_by_label("Address")
        original = editor.input_value()
        try:
            editor.fill(marker)
            page.get_by_role("button", name="Save", exact=True).click()
            expect(page.locator("#student-address")).to_have_text(marker)
            expect(page.locator("script#address-probe")).to_have_count(0)
            value = db_query("SELECT address FROM urs.student_profiles WHERE student_code = 'SYN-A';")
            assert value == marker
            assert page.locator("link[rel=stylesheet]").count() == 1
        finally:
            editor.fill(original)
            page.get_by_role("button", name="Save", exact=True).click()
            browser.close()
    print("T19/T29 PASS — literal markup persisted, rendered as text and produced no script element in Chromium")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--port", type=int, default=5186)
    verify(parser.parse_args().port)
