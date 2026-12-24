"""Use a disposable local instance on port 5368 with the same test password for both roles."""
import os
from pathlib import Path
from playwright.sync_api import expect, sync_playwright

BASE = "http://127.0.0.1:5368"


def check(page, password):
    page.route("**/*", lambda route: route.continue_()
               if route.request.url.startswith(BASE + "/") else route.abort())
    page.set_default_timeout(6000)
    page.goto(BASE + "/")
    page.locator("[data-choice=minimal]").click()

    def menu(width):
        page.set_viewport_size({"width": width, "height": 850})
        if width <= 1050:
            page.locator(".site-nav-button").click()
            return page.locator(".club-nav__mobile-actions")
        return page.locator(".club-header__actions")

    def login(role, destination):
        page.locator(f"#{role}-password").fill(password)
        page.locator(".admin-login-submit").click()
        expect(page).to_have_url(BASE + destination)

    menu(1366).get_by_text("Mitglied Login", exact=True).click()
    login("member", "/")
    expect(page.locator("header.club-header a[href='/mitglieder/login']")).to_have_count(0)
    expect(page.locator("header.club-header a[href='/admin']")).to_have_count(0)
    for width in [1366, 1051, 820, 375, 320]:
        actions = menu(width)
        entry = actions.get_by_text("Mitgliedbereich", exact=True)
        expect(entry).to_be_visible()
        expect(actions.locator("form[action='/mitglieder/auth/logout'] button")).to_be_visible()
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), width
        entry.click()
        expect(page).to_have_url(BASE + "/mitglieder")
        expect(page.locator(".member-sections a")).to_have_count(2)
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), width
        page.locator(".member-sections a[href='/mitglieder/fotos']").click()
        expect(page).to_have_url(BASE + "/mitglieder/fotos")
        page.locator(".member-navigation a[href='/mitglieder/dokumente']").click()
        expect(page).to_have_url(BASE + "/mitglieder/dokumente")
        page.locator(".club-brand").click()
        expect(page).to_have_url(BASE + "/")
        print(f"Member navigation {width}px OK")

    menu(375).get_by_text("Logout", exact=True).click()
    expect(page).to_have_url(BASE + "/")
    expect(menu(375).get_by_text("Mitglied Login", exact=True)).to_be_visible()
    page.goto(BASE + "/mitglieder/dokumente")
    expect(page.locator("#member-password")).to_be_visible()
    login("member", "/mitglieder/dokumente")
    menu(1366).get_by_text("Logout", exact=True).click()
    expect(page).to_have_url(BASE + "/")
    page.goto(BASE + "/mitglieder")
    expect(page.locator("#member-password")).to_be_visible()
    page.goto(BASE + "/admin/login")
    login("admin", "/admin")
    actions = menu(1366)
    expect(actions.locator("form[action='/admin/auth/logout']")).to_have_count(1)
    actions.get_by_text("Mitgliedbereich", exact=True).click()
    expect(page).to_have_url(BASE + "/mitglieder")
    expect(actions.locator("a[href='/admin']")).to_be_visible()
    print("Logout, protected direct links and admin access OK")


if __name__ == "__main__":
    test_password = Path(os.environ["PORTAL_TEST_PASSWORD_FILE"]).read_text().strip()
    with sync_playwright() as pw:
        browser = pw.chromium.launch(channel=os.getenv("PORTAL_BROWSER", "msedge"), headless=True)
        check(browser.new_page(), test_password)
        browser.close()
