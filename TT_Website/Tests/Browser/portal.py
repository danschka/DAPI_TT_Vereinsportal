"""Run with Playwright for Python against a seeded, disposable local TT_Website on port 5368.
The browser blocks all external HTTP requests. Does not submit forms or sign in.
Set PORTAL_BROWSER to another installed Playwright Chromium channel if necessary.
"""
import os

from playwright.sync_api import sync_playwright, expect


BASE = "http://127.0.0.1:5368"
LINKS = [
    "https://www.instagram.com/tischtennis1883bogen/",
    "https://tsv-bogen.regionalinfo.app/",
    "https://app.bewegungslandkarte.de/details/97f1c188-3495-45e3-ab83-b216e264d585",
]


def check(page, width):
    requests, errors = [], []

    def intercept(route):
        if route.request.url.startswith(BASE + "/"):
            route.continue_()
        else:
            requests.append(route.request.resource_type)
            route.abort()

    page.route("**/*", intercept)
    page.on("pageerror", lambda e: errors.append(str(e)))
    page.goto(BASE + "/kontakt")
    banner = page.locator("#cookie-panel")
    frame = page.locator("iframe.map-embed")
    expect(banner).to_be_visible()
    assert not frame.get_attribute("src")
    assert not requests
    assert page.evaluate("document.documentElement.scrollWidth") <= width
    page.locator("[data-choice=minimal]").click()
    page.reload()
    expect(banner).to_be_hidden()
    assert not frame.get_attribute("src") and not requests
    assert not page.evaluate("portalConsent.allowPlayer()")
    page.locator("#cookie-media").check()
    page.locator("[data-choice=save]").click()
    expect(frame).to_be_visible()
    assert frame.get_attribute("src")
    assert page.evaluate("portalConsent.allowPlayer()")
    page.locator("footer [data-cookie-open]").click()
    page.locator("#cookie-media").uncheck()
    page.locator("[data-choice=save]").click()
    expect(frame).to_be_hidden()
    assert not frame.get_attribute("src")

    for change in ["c.version='obsolete'", "c.time=0"]:
        page.evaluate("()=>{const c=JSON.parse(localStorage['tt-consent']);" + change +
                      ";localStorage['tt-consent']=JSON.stringify(c)}")
        page.reload()
        expect(banner).to_be_visible()
        assert not frame.get_attribute("src")
        page.locator("[data-choice=all]").click()
        expect(frame).to_be_visible()
        page.reload()
        expect(frame).to_be_visible()
        expect(banner).to_be_hidden()

    links = page.locator("footer .follow-club a").all()
    assert [a.get_attribute("href") for a in links] == LINKS
    for link in links:
        assert link.get_attribute("target") == "_blank" and link.get_attribute("aria-label")
        assert {"noopener", "noreferrer"} <= set(link.get_attribute("rel").split())
        expect(link).to_be_visible()
    assert page.locator(".instagram-link").count() == 1
    assert page.locator(".notice-bell").count() == 0
    assert page.evaluate("document.documentElement.scrollWidth") <= width
    if width > 1280:
        expect(page.locator(".subnav-switch:visible")).to_have_count(0)
        assert page.locator(".club-nav__link:visible span").evaluate_all(
            "(labels) => labels.length > 0 && labels.every(n => n.scrollWidth <= n.clientWidth + 1)"
        )
        page.locator('.club-nav__link[title="Spielbetrieb"]').hover()
        expect(page.locator("#subnav-mannschaften-cms")).to_be_visible()
    else:
        page.locator(".site-nav-button").click()
        submenu = page.locator('.subnav-switch[aria-label*="Spielbetrieb"]')
        submenu.click()
        expect(page.locator("#subnav-mannschaften-cms")).to_be_visible()
        page.locator("#subnav-mannschaften-cms a").first.click()
        expect(page.locator(".club-nav")).to_be_hidden()
        page.locator(".club-search summary").click()
        expect(page.locator(".club-search__input")).to_be_visible()
        page.keyboard.press("Escape")
        expect(page.locator(".club-search__input")).to_be_hidden()
    for path in ["/stammdatenaenderung", "/mitglied-werden", "/seite/mitgliedschaft", "/"]:
        page.goto(BASE + path)
        assert page.evaluate("""() => [...document.querySelectorAll('main h1, main h2, main .form-row')]
            .every(el => el.scrollWidth <= el.clientWidth + 2)"""), path
        if path == "/stammdatenaenderung":
            expect(page.locator("main")).not_to_contain_text("Mitgliedsnummer")
            options = page.locator(".request-option")
            expect(options).to_have_count(3)
            assert options.evaluate_all("""items => items.every((item, i) => i === 0 ||
                item.getBoundingClientRect().top >= items[i - 1].getBoundingClientRect().bottom + 8)"""), width
            assert page.locator("#request-notes").evaluate("""field =>
                field.offsetWidth >= field.closest('.request-notes').clientWidth - 2 &&
                field.getBoundingClientRect().top > document.querySelector('.request-options').getBoundingClientRect().bottom
            """), width
        if path == "/seite/mitgliedschaft":
            for url in ["/mitglied-werden", "/stammdatenaenderung"]:
                action = page.locator(f'main .plain-page-header a[href="{url}"]')
                expect(action).to_be_in_viewport()
                expect(page.locator(f'main a[href="{url}"]')).to_have_count(1)
            assert page.evaluate("""() => [...document.querySelectorAll('.member-chart-value')]
                .every(el => el.offsetHeight < 28)""")
    assert not errors, errors


if __name__ == "__main__":
    with sync_playwright() as pw:
        browser = pw.chromium.launch(channel=os.getenv("PORTAL_BROWSER", "msedge"), headless=True)
        for width in [1366, 1024, 820, 768, 375, 320]:
            tab = browser.new_page(viewport={"width": width, "height": 850})
            check(tab, width)
            tab.close()
            print(f"{width}px OK")
        browser.close()
