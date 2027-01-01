"""Windows integration check. Requires built Debug app, PostgreSQL tools, Chrome and Playwright."""
import ctypes
import sys
import threading
import os
import secrets
import ssl
import subprocess
import tempfile
import time
import urllib.request
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

root = Path(__file__).resolve().parents[1]
pg = Path(os.getenv("PG_BIN", r"C:\Program Files\PostgreSQL\bin"))
url = "https://localhost:57839"
app = ["dotnet", "bin/Debug/net10.0/Polygon.dll"]
password = secrets.token_hex(18)


def check_browser():
    with sync_playwright() as engine:
        browser = engine.chromium.launch(channel="chrome", headless=True)
        def session():
            page = browser.new_context(ignore_https_errors=True, base_url=url).new_page()
            page.set_default_timeout(6500)
            return page

        def login(page, name, allowed=True):
            page.goto("/account/login")
            page.fill("#login-username", name)
            page.fill("#login-password", password)
            page.click("button[type=submit]")
            if allowed:
                page.wait_for_url("**/projects")
            else:
                expect(page.locator("#login-username")).to_be_visible()

        admin, student = session(), session()
        for login_name in ("schooladmin", "studenttest", "purgetest"):
            student.goto("/account/register")
            for field, value in zip(("name", "login", "password", "confirm"),
                                    ("Ученик " + login_name, login_name, password, password)):
                student.fill("#register-" + field, value)
            student.click("button[type=submit]")
            student.wait_for_url("**/account/registration-success*")
        run(*app, "--grant-admin", "schooladmin", cwd=root / "Polygon")
        login(admin, "schooladmin")
        login(student, "studenttest")
        if "--shop" in sys.argv:
            check_shop(student, admin)
            browser.close()
            return
        if "--rewards" in sys.argv:
            check_rewards(student, admin)
            browser.close()
            return
        if "--tasks" in sys.argv:
            check_tasks(student, admin)
            browser.close()
            return
        for route in ("/admin", "/statistics"):
            student.goto(route)
            assert "/account/access-denied" in student.url
            admin.goto(route)
            assert route in admin.url
        student.goto("/projects")
        expect(student.locator('a[href="/admin"]')).to_have_count(0)
        student.goto("/projects/" + project)
        # The prerendered textarea can be visible before the interactive circuit is ready.
        comment = student.locator("#comments textarea")
        submit = student.locator("#comments button")
        for _ in range(20):
            comment.fill("Комментарий для проверки")
            if submit.is_enabled():
                break
            student.wait_for_timeout(250)
        expect(submit).to_be_enabled()
        submit.click()
        expect(student.get_by_text("Комментарий для проверки", exact=True)).to_be_visible()
        print("PASS registration, route authorization and feedback")
        admin.goto("/admin")
        admin.wait_for_timeout(550)
        expect(admin.locator("h1")).to_have_text("Панель администратора")
        answers = iter(["нет", "УДАЛИТЬ", "УДАЛИТЬ", "нет", "УДАЛИТЬ"])
        admin.add_init_script("window.confirm = window.prompt = () => { throw Error('disabled'); };")

        def button(name):
            return admin.get_by_role("button", name=name, exact=True).first

        def click(name):
            button(name).click()
            if name not in ("Пользователи", "Найти", "Комментарии", "Проекты", "Журнал действий", "Изменить проект", "Сохранить изменения"):
                dialog = admin.get_by_role("dialog")
                expect(dialog).to_be_visible()
                fits()
                if name.endswith("навсегда"):
                    answer = next(answers)
                    dialog.locator("input").fill(answer)
                    if answer != "УДАЛИТЬ":
                        expect(button("Подтвердить")).to_be_disabled()
                        click_cancel = dialog.get_by_text("Отмена")
                        click_cancel.click()
                        expect(dialog).not_to_be_visible()
                        return
                button("Подтвердить").click()
                expect(dialog).not_to_be_visible()
            admin.wait_for_timeout(220)

        def fits():
            assert admin.evaluate("document.documentElement.scrollWidth <= innerWidth")

        fits()
        admin.set_viewport_size({"width": 360, "height": 740})
        fits()
        theme = admin.locator("html").get_attribute("data-bs-theme")
        admin.locator(".theme-toggle").click()
        assert admin.locator("html").get_attribute("data-bs-theme") != theme
        fits()
        click("Пользователи")
        expect(admin.get_by_text("Ваш аккаунт")).to_have_count(0)
        for query in ("УЧеник", "STUDENTtest"):
            admin.fill('input[type=search]', query)
            click("Найти")
            expect(admin.get_by_text("Ученик studenttest", exact=True)).to_be_visible()
        fits()
        click("Заблокировать")
        expect(button("Разблокировать")).to_be_visible()
        student.goto("/account/settings")
        assert "/account/login" in student.url
        login(student, "studenttest", False)
        admin.goto("/admin")
        admin.wait_for_timeout(550)
        click("Пользователи")
        admin.fill('input[type=search]', "studenttest")
        click("Найти")
        click("Удалить аккаунт")
        click("Восстановить аккаунт")
        click("Разблокировать")
        login(student, "studenttest")
        click("Удалить аккаунт")
        student.goto("/admin")
        assert "/account/login" in student.url
        login(student, "studenttest", False)
        click("Восстановить аккаунт")
        login(student, "studenttest")
        print("PASS themes, mobile, search, block, deletion, restore and session invalidation")
        admin.goto("/projects/" + project)
        admin.wait_for_timeout(550)
        expect(admin.locator(".moderation")).to_have_count(0)
        admin.goto("/admin")
        admin.wait_for_timeout(550)
        click("Комментарии")
        click("Удалить комментарий")
        student.goto("/projects/" + project)
        expect(student.get_by_text("Комментарий для проверки", exact=True)).to_have_count(0)
        admin.goto("/admin")
        admin.wait_for_timeout(550)
        click("Комментарии")
        click("Восстановить комментарий")
        click("Проекты")
        for selector in (".identity h2 a", '.identity a[href^="/profiles/"]'):
            link = admin.locator(selector).first
            admin.mouse.move(1, 1)
            before = link.evaluate("el => getComputedStyle(el).color")
            link.hover()
            expect(link).to_have_css("text-decoration-line", "none")
            expect(link).not_to_have_css("color", before)
        click("Изменить проект")
        expect(admin.locator(".moderation form")).to_be_visible()
        expect(button("Изменить проект")).to_have_count(0)
        admin.go_back()
        expect(button("Проекты")).to_have_attribute("aria-pressed", "true")
        expect(admin.locator(".moderation form")).to_have_count(0)
        click("Изменить проект")
        admin.fill(".moderation label input >> nth=0", "Обновлённая работа")
        click("Сохранить изменения")
        expect(admin.locator(".identity h2")).to_have_text("Обновлённая работа")
        expect(admin.locator("dialog[open]")).to_have_count(0)
        stale = admin.context.new_page()
        stale.goto("/admin")
        stale.wait_for_timeout(550)
        stale.get_by_role("button", name="Проекты", exact=True).click()
        expect(stale.get_by_text("Удалить проект", exact=True)).to_be_visible()
        button("Удалить проект").click()
        expect(admin.get_by_role("dialog")).to_be_visible()
        admin.keyboard.press("Escape")
        expect(admin.locator("admin-confirmation")).to_have_count(0)
        click("Удалить проект")
        stale.get_by_text("Удалить проект", exact=True).click()
        stale.get_by_text("Подтвердить", exact=True).click()
        expect(stale.get_by_text("Восстановить проект", exact=True)).to_be_visible()
        stale.close()
        print("PASS stale tab, Escape and blocked browser popups")
        student.reload()
        expect(student.locator("h1")).to_have_text("Проект недоступен")
        assert student.request.get("/projects/" + project + "/cover").status == 404
        student.goto("/projects")
        expect(student.get_by_text("Обновлённая работа")).to_have_count(0)
        admin.goto("/admin")
        admin.wait_for_timeout(550)
        click("Проекты")
        click("Восстановить проект")
        student.goto("/projects/" + project)
        expect(student.get_by_text("Комментарий для проверки", exact=True)).to_be_visible()
        assert student.request.get("/projects/" + project + "/cover").status == 200
        click("Журнал действий")
        expect(admin.get_by_text("Аккаунт удалён", exact=True).first).to_be_visible()
        expect(admin.get_by_text("Проект восстановлен", exact=True)).to_be_visible()
        fits()
        click("Комментарии")
        expect(button("Удалить комментарий навсегда")).to_have_count(0)
        sql("main", f"""insert into reports(id, reporter_id, feedback_id, reason, status, created_at)
            select gen_random_uuid(), '{profile}', id, 'test', 'Pending', now() from feedback""")
        click("Удалить комментарий")
        click("Удалить комментарий навсегда")
        assert sql("main", "select count(*) from feedback") == b"1"
        click("Удалить комментарий навсегда")
        expect(admin.get_by_text("Записей нет.")).to_be_visible()
        assert sql("main", "select count(*) from feedback") == b"0"
        assert sql("main", "select count(*) from reports") == b"0"
        sql("main", f"""insert into feedback(id,project_id,author_id,body,created_at)
            values(gen_random_uuid(),'{project}','{profile}','another',now());
            insert into reports(id,reporter_id,feedback_id,reason,status,created_at)
            select gen_random_uuid(),'{profile}',id,'test','Pending',now() from feedback;
            insert into reports(id,reporter_id,project_id,reason,status,created_at)
            values(gen_random_uuid(),'{profile}','{project}','test','Pending',now());
            insert into projects(id,owner_id,title,description,stage,created_at,updated_at,is_hidden)
            values(gen_random_uuid(),'{profile}','Other','Other','Idea',now()-interval '1 day',now(),false)""")
        click("Проекты")
        expect(button("Удалить проект навсегда")).to_have_count(0)
        click("Удалить проект")
        click("Удалить проект навсегда")
        expect(admin.get_by_text("Обновлённая работа", exact=True)).to_have_count(0)
        assert sql("main", "select title from projects") == b"Other"
        for table in ["feedback", "reports", "tasks", "project_members"]:
            assert sql("main", f"select count(*) from {table}") == b"0", table
        assert sql("main", "select delta from point_events where task_id is null and event_type='ArchivedTaskReward'") == b"5"
        assert sql("main", f"select count(*) from profiles where id='{profile}'") == b"1"
        click("Журнал действий")
        for label in ["Проект удалён навсегда", "Комментарий удалён навсегда"]:
            expect(admin.get_by_text(label, exact=True)).to_be_visible()
        print("PASS permanent deletion, cancellation, dependencies, rewards and audit")
        click("Пользователи")
        admin.fill('input[type=search]', "purgetest")
        click("Найти")
        expect(button("Удалить аккаунт навсегда")).to_have_count(0)
        click("Удалить аккаунт")
        click("Удалить аккаунт навсегда")
        expect(button("Восстановить аккаунт")).to_be_visible()
        click("Удалить аккаунт навсегда")
        expect(admin.get_by_text("Записей нет.")).to_be_visible()
        click("Журнал действий")
        expect(admin.get_by_text("Аккаунт удалён навсегда", exact=True)).to_be_visible()
        login(session(), "purgetest", False)
        assert sql("main", "select count(*) from profiles where display_name like '%purgetest'") == b"0"
        print("PASS account purge confirmation, cancellation, audit and denied login")
        check_profiles(admin, student)
        browser.close()
        print("PASS edit, hide, restore, cover, gallery and merged audit")


def approve_project(page, admin, title):
    page.wait_for_url("**/mine")
    expect(page.locator(".queue")).to_contain_text(title)
    admin.goto("/admin")
    admin.wait_for_timeout(700)
    admin.get_by_role("button", name="На публикацию", exact=True).click()
    row = admin.locator(".queue article").filter(has_text=title)
    row.get_by_role("button", name="Опубликовать", exact=True).click()
    expect(row).to_have_count(0)
    page.goto("/mine")
    page.locator(".work-link").filter(has_text=title).first.click()


def check_shop(page, viewer):
    # Synthetic fixture in the disposable cluster only.
    uid = sql("auth", """select id from "AspNetUsers" where user_name='studenttest'""").decode()
    sql("main", f"""update profiles set vertices=500, experience=300 where id='{uid}';
        update projects set owner_id='{uid}', cover=null where id='{project}'""")

    def click(name):
        page.get_by_role("button", name=name, exact=True).first.click()

    def screenshot(name):
        if output := os.getenv("POLYGON_SHOP_SCREENSHOTS"):
            page.screenshot(path=Path(output) / f"{name}.png")

    page.goto("/projects")
    page.set_default_timeout(15000)
    page.locator('.site-nav a[href="/shop"]').click()
    expect(page.locator(".product")).to_have_count(15, timeout=15000)
    screenshot("store")
    for title in ("Инвентарь", "Магазин"):
        page.locator(".boutique .bar a").click()
        expect(page.locator(".boutique h1")).to_have_text(title)
    expect(page.locator(".product")).to_have_count(15)
    page.get_by_label("Поиск по коллекции").fill("Полярис")
    expect(page.locator(".product")).to_have_count(5)
    page.get_by_label("Поиск по коллекции").fill("")
    page.get_by_label("Редкость", exact=True).select_option(label="Diamond")
    expect(page.locator(".product")).to_have_count(3)
    page.get_by_label("Редкость", exact=True).select_option(index=0)
    frame = page.locator(".product").filter(has_text="Хрусталь").filter(has_text="Pebble")
    frame.get_by_role("button", name="Купить 50 вертексов").click()
    expect(frame.locator(".preview .engraving")).to_have_text("Pebble")
    expect(frame.locator("h3")).to_have_text("Хрусталь")
    frame.get_by_role("button", name="Отмена").click()
    frame.get_by_role("button", name="Купить 50 вертексов").click()
    frame.get_by_role("button", name="Подтвердить 50 вертексов").click()
    click("Надеть")
    expect(page.locator(".profile-menu .shop-frame")).to_be_visible()
    page.locator(".filters").get_by_role("button", name="Проекты", exact=True).click()
    expect(page.locator(".product")).to_have_count(12)
    expect(page.locator(".product .preview .engraving")).to_have_text(["Shard"] * 6 + ["Crystal"] * 6)
    themes = ["Фарфор", "Танзанит", "Чёрный жемчуг", "Кварц", "Чароит", "Обсидиан"]
    for design, name in enumerate(["Фарфор", "Кварц", "Танзанит", "Чароит", "Чёрный жемчуг", "Обсидиан"], 1):
        expect(page.locator(f".product:has(.skin-{design}) h3")).to_have_text([name, name])
    expect(page.locator(".product h3")).to_have_text([name for name in themes for _ in range(2)])
    screenshot("products")
    page.locator("label select").select_option(project)
    for count in (1, 2):
        click("Купить 70 вертексов")
        click("Подтвердить 70 вертексов")
        click("Применить")
        expect(page.get_by_text("Применено", exact=True)).to_have_count(count)
    expect(page.locator(".wallet")).to_contain_text("310")
    page.locator(".boutique .bar a").click()
    expect(page.locator(".product")).to_have_count(6)
    expect(page.locator(".collection-heading")).to_have_count(3)
    expect(page.locator(".collection-heading").filter(has_text="Оникс")).to_have_count(0)
    screenshot("collections")
    crystal = page.locator(".collection").filter(has_text="Хрусталь")
    crystal.locator(".collection-heading button").click()
    expect(crystal.locator(".product")).to_be_hidden()
    crystal.locator(".collection-heading button").click()
    expect(crystal.locator(".product")).to_be_visible()
    expect(page.locator(".profile-shell aside .rank-line").first).to_contain_text("310")
    earned = page.locator(".product").filter(has_text="Награда за уровень 1")
    expect(earned.locator(".preview .engraving")).to_have_text("Pebble")
    expect(earned.locator("h3")).to_have_text("Аметист")
    earned.get_by_role("button", name="Надеть").click()
    expect(earned.get_by_role("button", name="Применено")).to_be_visible()
    expect(page.locator(".profile-menu .ranked text")).to_have_text("3")
    expect(page.locator(".wallet")).to_contain_text("310")
    expect(page.locator("summary").filter(has_text="История покупок")).to_contain_text("3")
    page.wait_for_timeout(500)
    expect(page.get_by_text("Вернуть рамку уровня")).to_have_count(0)
    expect(page.locator(".profile-menu .shop-frame")).to_have_count(0)
    page.goto("/projects/" + project)
    page.wait_for_timeout(500)
    expect(page.get_by_role("button", name="Подписаться", exact=True)).to_have_count(0)
    viewer.goto("/projects/" + project)
    viewer.get_by_role("button", name="Подписаться", exact=True).click()
    expect(viewer.get_by_text("Отписаться", exact=True)).to_be_visible()
    for width, mode in [(390, "dark"), (1280, "light")]:
        page.set_viewport_size({"width": width, "height": 900})
        page.evaluate("(theme) => localStorage.setItem('polygon-theme', theme)", mode)
        viewer.set_viewport_size({"width": width, "height": 900})
        viewer.evaluate("(theme) => localStorage.setItem('polygon-theme', theme)", mode)
        viewer.goto("/following?q=Sample")
        expect(viewer.locator(".shop-skin").first).to_be_visible()
        for route in ("/shop", "/inventory", "/projects?q=Sample&stage=Idea", "/mine?q=Sample", "/projects/" + project):
            page.goto(route)
            page.wait_for_timeout(400)
            expect(page.locator("html")).to_have_attribute("data-bs-theme", mode)
            if route in ("/shop", "/inventory", "/projects/" + project):
                expect(page.locator('.profile-shell nav a[href="/shop"]')).to_be_visible()
                screenshot(route.split("/")[1] + str(width))
            if route.startswith(("/projects", "/mine", "/following")):
                expect(page.locator(".shop-skin").first).to_be_visible()
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
            assert page.locator(".shop-frame,.shop-trim img").evaluate_all(
                "(images) => images.every(i => i.complete && i.naturalWidth > 0)")
    print("PASS shop browser")


def check_rewards(student, admin):
    check_tasks(student, admin)
    guest = student.context.browser.new_page(ignore_https_errors=True)
    route = "/projects?q=Sample&stage=Idea"
    guest.goto(url + route)
    guest.locator(".work a.support").first.click()
    guest.fill("#login-username", "studenttest")
    guest.fill("#login-password", password)
    guest.click("button[type=submit]")
    guest.wait_for_url(url + route, timeout=7000)
    expect(guest.locator(".work .support").first).to_have_attribute("aria-pressed", "false")
    guest.close()
    for base in ("/projects", "/following", "/mine"):
        student.goto(base + "?q=Sample&stage=Idea")
        expect(student.locator("input[type=search]")).to_have_value("Sample")
    print("PASS account return URL and gallery filters")
    admin.goto("/admin")
    admin.wait_for_timeout(800)
    def click(name):
        admin.get_by_role("button", name=name, exact=True).first.click()
    click("Экономика")
    expect(admin.locator("dt:has-text('На проверке') + dd")).to_have_text("1")
    click("Начислить")
    expect(admin.get_by_role("dialog")).to_be_visible()
    admin.keyboard.press("Escape")
    expect(admin.get_by_role("dialog")).to_have_count(0)
    click("Отклонить")
    admin.get_by_label("Основание", exact=True).fill("Проверка отклонения")
    click("Подтвердить")
    expect(admin.locator(".notice")).to_have_text("Заявка отклонена.")
    click("История операций")
    admin.locator("button.person").filter(has_text="studenttest").first.click()
    admin.get_by_label("Изменение XP").fill("70")
    admin.get_by_label("Изменение V").fill("350")
    click("Корректировать")
    admin.get_by_label("Основание", exact=True).fill("Проверка прогресса")
    click("Подтвердить")
    expect(admin.locator("fieldset .balances strong").first).to_contain_text("220 XP")
    student.goto("/account/settings")
    path = student.locator(".avatar-editor .ranked img").get_attribute("src").removesuffix("/avatar")
    admin.goto(path)
    expect(admin.locator("main header")).to_contain_text("Уровень 2")
    expect(admin.get_by_role("progressbar", name="Прогресс уровня")).to_have_count(0)
    expect(admin.locator("main header img[alt='Вертексы']")).to_have_count(0)
    for width, mode in [(390, "dark"), (1280, "light")]:
        student.set_viewport_size({"width": width, "height": 850})
        student.evaluate("(theme) => localStorage.setItem('polygon-theme', theme)", mode)
        for route in [path, "/account/settings", "/projects", "/mine", "/following"]:
            student.goto(route)
            student.wait_for_timeout(400)
            assert student.evaluate("document.documentElement.scrollWidth <= innerWidth")
            if route == path:
                expect(student.get_by_role("progressbar", name="Прогресс уровня")).to_have_attribute("aria-valuenow", "60")
                expect(student.get_by_text("120 / 200 XP", exact=True)).to_be_visible()
            if route == "/account/settings":
                panel = student.locator(".avatar-editor")
                expect(panel.get_by_role("progressbar")).to_have_count(0)
                expect(student.locator("aside [role=progressbar]")).to_have_count(0)
                assert panel.locator(".ranked").bounding_box()["width"] >= 72
                if output := os.getenv("POLYGON_REWARD_SCREENSHOTS"):
                    panel.screenshot(path=Path(output) / f"panel-{mode}.png")
            if route == path and (output := os.getenv("POLYGON_REWARD_SCREENSHOTS")):
                student.locator("main header").first.screenshot(path=Path(output) / f"rank-{mode}.png")
    print("PASS admin approval, adjustment, private balance, progress, profiles and galleries")


def check_profiles(admin, student):
    def visit(page, path):
        page.goto(path)
        page.wait_for_timeout(650)

    def fits(page):
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")

    def press(page, name):
        page.get_by_role("button", name=name, exact=True).click()
        page.wait_for_timeout(300)

    visit(admin, "/account/settings")
    expect(admin.locator("h1")).to_have_text("Настройки")
    fits(admin)
    upload = admin.locator('input[type=file]')
    upload.set_input_files({"name": "bad.txt", "mimeType": "text/plain", "buffer": b"bad"})
    expect(admin.locator(".avatar-editor [role=alert]")).to_be_visible()
    upload.set_input_files(root / "Polygon/Data/Demo/robot.jpg")
    press(admin, "Сохранить фото")
    admin.wait_for_url("**/account/settings?saved=avatar")
    avatar = admin.locator(".avatar-editor .ranked img").get_attribute("src")
    assert admin.request.get(avatar).headers["content-type"] == "image/jpeg"
    visit(student, avatar.removesuffix("/avatar"))
    assert student.locator(".avatar img").get_attribute("src") == avatar
    admin.wait_for_timeout(600)
    press(admin, "Убрать фото")
    expect(admin.locator(".avatar-editor")).to_be_visible()
    assert admin.request.get(avatar).url.endswith("/images/avatar-orbit.png")
    print("PASS profile, avatar validation, upload, public display and reset")
    admin.locator(".site-nav").get_by_text("Команды").click()
    admin.wait_for_timeout(650)
    admin.fill('input[aria-label="Название команды"]', "Studio Purple")
    press(admin, "Создать команду")
    expect(admin.locator("h3")).to_have_text("Studio Purple")
    admin.fill('input[aria-label="Логин участника"]', "studenttest")
    press(admin, "Пригласить")
    expect(admin.get_by_text("Приглашён", exact=True)).to_be_visible()
    fits(admin)
    admin.locator("a.new-project").click()
    admin.wait_for_timeout(500)
    assert admin.locator(".editor select").first.input_value()
    admin.fill(".editor input[maxlength='150']", "Shared studio")
    admin.locator(".editor textarea").first.fill("Создаём новый проект вместе с командой и проверяем доступ всех участников")
    admin.locator(".editor button[type=submit]").click()
    approve_project(admin, admin, "Shared studio")
    expect(admin.locator("h1")).to_have_text("Shared studio")
    expect(admin.locator(".people h2").first).to_contain_text("Studio Purple")
    visit(student, "/mine")
    expect(student.get_by_text("Shared studio", exact=True)).to_have_count(0)
    visit(student, "/account/teams")
    press(student, "Принять")
    expect(student.locator("h3")).to_have_text("Studio Purple")
    expect(student.get_by_text("Пригласить", exact=True)).to_have_count(0)
    fits(student)
    student.get_by_role("navigation", name="Разделы").get_by_text("Мои проекты").click()
    expect(student.locator(".work h2")).to_have_text("Shared studio")
    for path in ("/projects?q=Studio", "/following?q=Studio", "/mine?q=Studio"):
        visit(student, path)
        assert student.locator("input[type=search]").input_value() == "Studio"
        if not path.startswith("/following"):
            expect(student.get_by_text("Shared studio", exact=True)).to_be_visible()
        fits(student)
    expect(student.locator(".row-work .edit-project")).to_have_count(0)
    visit(admin, "/mine")
    fits(admin)
    card = admin.locator(".row-work").filter(has_text="Shared studio")
    card.locator("h2").hover()
    expect(card.locator("h2")).to_have_css("text-decoration-line", "none")
    card.locator(".author").hover()
    expect(card.locator(".author")).to_have_css("text-decoration-line", "none")
    expect(card.locator(".edit-project")).to_be_visible()
    card.locator(".author img").click()
    admin.locator(".row-work").filter(has_text="Shared studio").locator(".edit-project").click()
    admin.fill(".editor input[maxlength='150']", "Shared studio revised")
    press(admin, "Сохранить изменения")
    expect(admin.locator(".project-heading h1")).to_have_text("Shared studio revised")
    visit(admin, "/account/teams")
    fits(admin)
    expect(admin.get_by_text("Приглашён", exact=True)).to_have_count(0)
    press(admin, "Удалить команду")
    expect(admin.locator("dialog[open] [role=alert]")).to_have_count(0)
    admin.keyboard.press("Escape")
    expect(admin.locator("dialog[open]")).to_have_count(0)
    press(admin, "Удалить команду")
    press(admin, "Удалить")
    expect(admin.locator(".boards article")).to_have_count(0)
    visit(student, "/mine")
    expect(student.locator(".row-work h2")).to_have_text("Shared studio revised")
    visit(student, "/projects/create")
    student.locator(".editor details summary").click()
    student.fill(".editor details input", "Inline team")
    press(student, "Создать и выбрать")
    expect(student.locator(".editor select").first.locator("option:checked")).to_contain_text("Inline team")
    print("PASS mobile and desktop team invitations, team publishing, membership and galleries")


def check_tasks(page, outsider):
    from datetime import datetime, timedelta, timezone

    def fits():
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")

    def create(title):
        page.goto("/projects/create")
        page.wait_for_timeout(800)
        page.fill(".project-editor input[maxlength='150']", title)
        page.fill("#word-count + textarea", "Создаём карту интересных мест для прогулок и экскурсий по нашему городу вместе")
        fits()

    def publish(title):
        page.click(".project-editor button[type=submit]")
        approve_project(page, outsider, title)
        expect(page.locator("h1")).to_have_text(title)
        page.reload()
        expect(page.locator("h1")).to_have_text(title)
        page.wait_for_timeout(600)

    def fill_task(name):
        fields = page.locator(".task-draft")
        fields.locator("input[maxlength='200']").fill(name)
        fields.locator("input[type=date]").fill(datetime.now(timezone(timedelta(hours=3))).date().isoformat())
        fields.locator("select").nth(1).select_option("High")
        assignee = fields.locator("select").last
        expect(assignee.locator("option")).to_have_count(2)
        assignee.select_option(index=1)
        expect(assignee).not_to_have_value("")

    sql("main", f"""insert into project_members(project_id, profile_id, team_role, joined_at)
        select '{project}', id, 'Member', now() from profiles where display_name like '%studenttest'""")
    page.goto("/projects/" + project)
    expect(page.locator("h1")).to_have_text("Sample")
    expect(page.locator(".task-card .Overdue")).to_have_count(1)
    expect(page.locator(".priority-badge.Normal")).to_have_count(1)
    print("PASS opening migrated project with overdue task")
    create("Пробный проект")
    publish("Пробный проект")
    print("PASS create and reopen without tasks")
    create("Карта города")
    page.click(".add-task")
    fill_task("Проверить маршрут")
    publish("Карта города")
    expect(page.locator(".task-card .Soon")).to_have_count(1)
    expect(page.locator(".priority-badge.High")).to_have_count(1)
    outsider.goto(page.url)
    expect(outsider.locator("h1")).to_have_text("Карта города")
    expect(outsider.locator(".task-card")).to_have_count(0)
    expect(page.get_by_text("Подписаться", exact=True)).to_have_count(0)
    expect(page.locator("aside #tasks .task-card")).to_have_count(1)
    expect(page.locator("project-view nav")).to_have_count(0)
    page.click(".task-create summary")
    fill_task("Собрать отзывы")
    page.click(".task-create button")
    expect(page.locator(".task-card")).to_have_count(2)
    page.locator(".edit-task").first.click()
    page.locator(".task-edit select").first.select_option("Completed")
    expect(page.locator(".stage-badge.Completed")).to_have_count(1)
    page.reload()
    expect(page.locator(".stage-badge.Completed")).to_have_count(1)
    print("PASS task creation, private access, priority, deadline and stage persistence")
    page.get_by_role("button", name="Запросить помощь").click()
    page.fill("#help textarea", "Проверить карту")
    page.fill("#help input", "https://example.org/form")
    page.get_by_role("button", name="Сохранить запрос").click()
    expect(page.locator("#help .survey")).to_be_visible()
    outsider.reload()
    outsider.wait_for_timeout(600)
    outsider.get_by_role("button", name="Предложить помощь").click()
    outsider.fill("#help textarea", "Проверю маршрут")
    outsider.get_by_role("button", name="Отправить отклик").click()
    expect(outsider.locator("#help article")).to_have_count(1)
    expect(outsider.locator("#comments article")).to_have_count(0)
    page.reload()
    page.wait_for_timeout(600)
    if "--rewards" in sys.argv:
        page.locator("#help article summary").click()
        page.get_by_role("button", name="Полезный отзыв").click()
        expect(page.locator("#help article")).to_contain_text("✓ Полезный отзыв")
    page.get_by_role("button", name="Закрыть набор").click()
    expect(page.locator("#help h3")).to_contain_text("Набор закрыт")
    page.click(".publish summary")
    page.fill(".publish textarea", "Проверили маршрут")
    page.locator(".publish select").last.select_option(index=1)
    page.click(".publish button")
    expect(page.locator("#blog a[href^='#feedback-']")).to_have_count(1)
    post = page.locator("#blog article")
    post.get_by_role("button", name="Изменить запись").click()
    post.locator("textarea").fill("Проверили оба маршрута")
    page.get_by_role("button", name="Сохранить", exact=True).click()
    expect(page.locator("#blog article")).to_contain_text("Проверили оба маршрута")
    expect(page.locator("#blog a[href^='#feedback-']")).to_have_count(1)
    page.get_by_role("button", name="Удалить запись").click()
    expect(page.locator("dialog[open]")).to_be_visible()
    expect(page.locator("dialog[open] [role=alert]")).to_have_count(0)
    page.keyboard.press("Escape")
    expect(page.locator("dialog[open]")).to_have_count(0)
    print("PASS public help responses, closure, blog editing and reference")
    details_url = page.url
    page.goto("/account/settings")
    profile = page.get_by_role("navigation", name="Разделы")
    profile.get_by_role("link", name="Мои задачи", exact=True).click()
    page.wait_for_url("**/my-tasks")
    expect(profile.locator("a.active")).to_have_text("Задачи")
    assert sql("main", "select count(*) from tasks t join profiles p on t.assignee_id=p.id "
               "where p.display_name like '%studenttest'") == b"2"
    expect(page.locator(".task-card")).to_have_count(2)
    guest = page.context.browser.new_page(ignore_https_errors=True)
    guest.goto(url + "/my-tasks")
    expect(guest.locator(".task-card")).to_have_count(0)
    assert "/account/login" in guest.url or guest.get_by_text("Требуется авторизация").is_visible()
    guest.close()
    print("PASS profile tasks tab, active state and guest restriction")
    for path in (details_url, "/my-tasks", "/projects/create"):
        page.goto(path)
        page.wait_for_timeout(700)
        if path == "/my-tasks":
            expect(page.locator(".task-card")).to_have_count(2)
        if path == "/projects/create":
            page.click(".add-task")
            expect(page.locator(".task-draft")).to_be_visible()
        for width in (1280, 375, 320):
            page.set_viewport_size({"width": width, "height": 850})
            for mode in ("dark", "light"):
                if page.locator("html").get_attribute("data-bs-theme") != mode:
                    page.click(".theme-toggle")
                expect(page.locator("html")).to_have_attribute("data-bs-theme", mode)
                fits()
                if output := os.getenv("POLYGON_TASK_SCREENSHOTS"):
                    page.wait_for_timeout(300)
                    name = path.split("/")[-1] if path.startswith("/") else "project"
                    page.locator("main").screenshot(path=Path(output) / f"{name}-{width}-{mode}.png")
    print("PASS my tasks, both themes and desktop/mobile widths")


def verify_isolation(cmd):
    # Explicit DLL and EF invocations never use an IDE launch profile.
    if env.get("NEON_DATABASE_URL") != "" or env["APPDATA"] != temp or (Path(temp) / "Microsoft" / "UserSecrets").exists():
        raise RuntimeError("Unexpected secrets configuration")
    if (root / "Polygon/appsettings.Development.json").exists():
        raise RuntimeError("Unexpected development overrides")
    if any("connection" in str(arg).lower() or "neon_database_url" in str(arg).lower() for arg in cmd):
        raise RuntimeError("Unexpected command line overrides")
    for name in ("Main", "Auth"):
        expected = f"Host=127.0.0.1;Port=55873;Username=polygon_test;Database=polygon_{name.lower()}_dev"
        if env.get("ConnectionStrings__Polygon" + name) != expected:
            raise RuntimeError("Unexpected database target")


def run(*cmd, **kwargs):
    if cmd[0] == "dotnet":
        verify_isolation(cmd)
    return (subprocess.run(cmd, check=True, env=env, stdout=subprocess.DEVNULL if "start" in cmd else subprocess.PIPE,
                          **kwargs).stdout or b"").strip()


project = "00000000-0000-0000-0000-000000000022"
profile = "00000000-0000-0000-0000-000000000011"
with tempfile.TemporaryDirectory(prefix="polygon-admin-") as temp:
    cluster = Path(temp) / "pg"
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(
        ("PG", "DOTNET_", "ASPNETCORE_", "CONNECTIONSTRINGS", "NEON_", "RENDER", "CUSTOMCONNSTR_", "SQLCONNSTR_", "SQLAZURECONNSTR_", "MYSQLCONNSTR_", "AUTHENTICATION__"))}
    env.update(PGHOST="127.0.0.1", PGPORT="55873", PGUSER="polygon_test", PGPASSWORD=secrets.token_hex(24),
               DOTNET_ENVIRONMENT="Development", ASPNETCORE_ENVIRONMENT="Development",
               APPDATA=temp, TEMP=temp, TMP=temp, NEON_DATABASE_URL="", Logging__LogLevel__Default="Warning")
    for key in ("Main", "Auth"):
        env["ConnectionStrings__Polygon" + key] = (
            f"Host=127.0.0.1;Port=55873;Username=polygon_test;Database=polygon_{key.lower()}_dev")
    # Supply initdb with an in-memory Windows pipe, never a password file.
    pipe = r"\\.\pipe\polygon-" + secrets.token_hex(20)
    kernel = ctypes.windll.kernel32
    kernel.CreateNamedPipeW.restype = ctypes.c_void_p
    handle = ctypes.c_void_p(kernel.CreateNamedPipeW(pipe, 2, 8, 1, 512, 512, 0, None))
    def supply_password():
        kernel.ConnectNamedPipe(handle, None)
        data = (env["PGPASSWORD"] + "\n").encode()
        kernel.WriteFile(handle, data, len(data), None, None)
        kernel.FlushFileBuffers(handle)
        kernel.CloseHandle(handle)
    threading.Thread(target=supply_password, daemon=True).start()
    run(pg / "initdb.exe", "-D", cluster, "-U", "polygon_test", "-A", "scram-sha-256", "--pwfile=" + pipe,
        "--encoding=UTF8", "--locale=C")
    run(pg / "pg_ctl.exe", "-D", cluster, "-l", Path(temp) / "server.log", "-o", "-h 127.0.0.1 -p 55873", "-w", "start")
    try:
        def sql(db, query):
            return run(pg / "psql.exe", "-XwAt", "-d", "polygon_" + db + "_dev", "-c", query)

        for db in ("auth", "main"):
            run(pg / "createdb.exe", "polygon_" + db + "_dev")
            assert sql(db, "select inet_server_addr(),inet_server_port(),current_database()") == (
                "127.0.0.1|55873|polygon_" + db + "_dev").encode()
        if "--reward-services" in sys.argv:
            result = run("dotnet", "run", "--file", "tests/RewardChecks.cs", cwd=root)
            assert b"PASS shop" in result and b"PASS migration" in result and b"PASS support" in result
            print("PASS reward services, permissions, support, ledger, quotas and concurrency")
            raise SystemExit(0)
        for context, previous in (("AppDbContext", "ProjectGallery"), ("AuthDbContext", "InitialAuth")):
            migration = ["dotnet", "ef", "database", "update", "--no-build", "--project", "Polygon", "--context", context]
            run(*migration, previous, cwd=root)
            if context == "AppDbContext":
                sql("main", f"""insert into profiles(id,display_name) values('{profile}','Synthetic');
                insert into projects(id,owner_id,title,description,stage,created_at,updated_at,is_hidden,cover)
                values('{project}','{profile}','Sample','one two three four five six seven eight nine ten',
                'Idea',now(),now(),false,decode('ffd8ffd9','hex'));
                insert into project_members(project_id,profile_id,team_role,joined_at)
                values('{project}','{profile}','Owner',now());
                insert into tasks(id,project_id,assignee_id,title,created_at,due_at)
                values(gen_random_uuid(),'{project}','{profile}','Task',now(),now());
                insert into point_events(id,profile_id,task_id,event_type,delta,created_at)
                select gen_random_uuid(),'{profile}',id,'TaskReward',5,now() from tasks""")
            else:
                sql("auth", f"""insert into "AspNetUsers"(id,user_name,email_confirmed,phone_number_confirmed,
                two_factor_enabled,lockout_enabled,access_failed_count) values('{profile}','Synthetic',false,false,false,true,0)""")
            if context == "AppDbContext":
                run(*migration, "20261223164150_ContentRevisions", cwd=root)
                tables = ("profiles", "projects", "reward_entries", "tasks", "project_members", "point_events")
                def snapshot():
                    return [sql("main", f"select to_jsonb(t) - 'avatar_frame' - 'card_skin' - 'task_skin' "
                               f"- 'item_code' from {table} t order by 1") for table in tables]
                before = snapshot()
            run(*migration, cwd=root)
            if context == "AppDbContext":
                assert before == snapshot(), "Shop migration altered existing records"
        assert sql("auth", """select count(*) from "AspNetUsers" where user_name='Synthetic'
            and not is_blocked and not is_deleted""") == b"1"
        assert sql("main", f"""select count(*) from projects p join profiles u on p.owner_id=u.id
            where p.id='{project}' and u.id='{profile}' and p.title='Sample'
            and p.team_id is null and u.avatar is null and p.cover=decode('ffd8ffd9','hex')""") == b"1"
        assert sql("main", "select count(*) from teams") == b"0"
        assert sql("main", "select count(*) from project_members m join tasks t on t.project_id=m.project_id "
                   "and t.assignee_id=m.profile_id join point_events e on e.task_id=t.id "
                   "where e.delta=5 and e.event_type='TaskReward'") == b"1"
        for context in ("AppDbContext", "AuthDbContext"):
            run("dotnet", "ef", "migrations", "has-pending-model-changes", "--no-build",
                "--project", "Polygon", "--context", context, cwd=root)
        print("PASS upgrade from previous migrations, memberships, task rewards and both snapshots")
        verify_isolation([*app, "--urls", url])
        server = subprocess.Popen([*app, "--urls", url], cwd=root / "Polygon", env=env,
                                  stdout=subprocess.DEVNULL)
        try:
            for _ in range(40):
                try:
                    urllib.request.urlopen(url + "/health", context=ssl._create_unverified_context(), timeout=1).close()
                    break
                except OSError:
                    if server.poll() is not None:
                        raise
                    time.sleep(.25)
            try:
                check_browser()
                if any(x in sys.argv for x in ("--tasks", "--rewards", "--shop")):
                    raise SystemExit(0)
                result = run("dotnet", "run", "--file", "tests/AdminChecks.cs", cwd=root)
                assert b"PASS service permissions" in result
                print("PASS service permissions, self protection, stale sessions and external login")
            except Exception as error:
                # Browser diagnostics can contain hidden form values.
                import traceback
                print(type(error).__name__, [frame.lineno for frame in traceback.extract_tb(error.__traceback__)
                      if frame.filename == __file__])
                raise SystemExit(1) from None
        finally:
            server.terminate()
            server.wait()
    finally:
        run(pg / "pg_ctl.exe", "-D", cluster, "-m", "fast", "-w", "stop")
