import hashlib,zipfile
from pathlib import Path
from PIL import Image
from reportlab.pdfgen import canvas
from reportlab.lib.pagesizes import A4
from reportlab.lib.colors import HexColor
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.lib.utils import ImageReader
root=Path(".")
txt=root/"H1R0-Bridge-Claude-Design-Audit.txt"
assert hashlib.sha256(txt.read_bytes()).hexdigest()=="e4f883127ccac990fed24f6d96b2244020c3b25465a31c6b952287700a7c8656", "Audit source differs from original"
desktop=[
("desktop-dark-top","Обзор — тёмная тема"),("desktop-light-top","Обзор — светлая тема"),("desktop-dark-tools","Инструменты — тёмная тема"),("desktop-light-tools","Инструменты — светлая тема"),("desktop-dark-bindings","Бинды — тёмная тема"),("desktop-light-bindings","Бинды — светлая тема"),("desktop-dark-theme","Оформление — тёмная тема"),("desktop-light-theme","Оформление — светлая тема"),("desktop-ipc-active","Локальный канал — запущен"),("desktop-ipc-stopped","Локальный канал — остановлен"),("desktop-diagnostics","Результат фоновой диагностики"),("desktop-diagnostic-stop","Отмена фоновой диагностики"),("desktop-gaming-block","Игровой режим: захват запрещён"),("desktop-bindings","Стандартные сочетания"),("desktop-stopped","Аварийная остановка"),("desktop-invalid-schedule","Ошибка расписания"),("desktop-schedule","Настройки расписания сохранены"),("desktop-narrow-home","Минимальное окно — обзор"),("desktop-narrow-tools","Минимальное окно — инструменты"),("desktop-narrow-bindings","Минимальное окно — бинды"),("desktop-narrow-theme","Минимальное окно — оформление")]
remote=[
("remote-checking","Реальная проверка связи"),("remote-live-dark","Подключено — тёмная тема"),("remote-live-light","Подключено — светлая тема"),("remote-disconnected","Ожидание связи"),("remote-invalid-token","Неверный токен отклонён"),("remote-inflight-disconnect","Отключение во время запроса"),("remote-local-disconnect","Локальное отключение"),("remote-revoked","Доступ отозван на сервере"),("remote-settings","Настройки темы"),("remote-invalid-schedule","Ошибка расписания"),("remote-history","История событий")]
pdfmetrics.registerFont(TTFont("Body","/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"))
pdfmetrics.registerFont(TTFont("Bold","/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"))
pdf=root/"Bridge-screenshots.pdf"
c=canvas.Canvas(str(pdf),pagesize=A4,pageCompression=1)
c.setTitle("H1R0 Bridge — визуальный отчёт для Claude")
W,H=A4
def line(x,y,s,size=11,bold=False,color="#252536"):
    c.setFillColor(HexColor(color));c.setFont("Bold" if bold else "Body",size);c.drawString(x,y,s)
line(38,H-55,"H1R0 BRIDGE / AURA NEXUS",12,True,"#6043a2")
line(38,H-103,"Визуальный отчёт",25,True)
notes=["17 декабря 2026 • кандидаты разработки, не релиз 1.0","PR #31 · bbaabab · Windows WPF · 43 проверки успешно","PR #28 · 8efc0b8 · Chromium, реальный HTTP · 35 проверок успешно","Обе ветки прошли общий и визуальный CI и объединены.","32 изображения из CI: навигация, локальный IPC, подключение,","обе темы, отмена запросов и прочие проверенные состояния.","Прозрачный фон WPF заполнен цветом соответствующей темы.","Это снимки визуального дерева, не физического рабочего стола.","Мобильная часть — локальный сервер, не физический iPhone.","Статические кадры не подтверждают плавность анимации.","PDF повторно собран из тех же оригинальных кадров CI."]
for i,n in enumerate(notes):line(38,H-153-i*25,n,10)
line(38,42,"GitHub Actions: 49917083839 · 49917323764",9)
c.showPage()
for i,(name,title) in enumerate(desktop+remote,2):
    is_desktop=i<=22
    base=Path("/tmp/bridge-export")/("desktop" if is_desktop else "remote")
    matches=list(base.rglob(name+".png"))
    assert len(matches)==1, name
    im=Image.open(matches[0]).convert("RGBA")
    if is_desktop:
        bg="#edf0f7" if "light" in name else "#10111c"
        surface=Image.new("RGBA",im.size,bg);surface.alpha_composite(im);im=surface
    im=im.convert("RGB")
    line(32,H-42,title,17,True)
    line(32,H-63,"Windows WPF · PR #31 · bbaabab" if is_desktop else "Chromium · PR #28 · 8efc0b8 · не физический iPhone",9)
    scale=min((W-64)/im.width,(H-124)/im.height)
    w,h=im.width*scale,im.height*scale
    c.drawImage(ImageReader(im),(W-w)/2,40+(H-124-h)/2,w,h)
    line(32,23,"Кадр CI · "+name,8)
    c.setFont("Body",8);c.drawRightString(W-32,23,f"{i}/33")
    c.showPage()
c.save()
from pypdf import PdfReader
assert len(PdfReader(pdf).pages)==33
archive=root/"H1R0-Bridge-Claude-Audit.zip"
with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
    z.write(txt,txt.name);z.write(pdf,pdf.name)
with zipfile.ZipFile(archive) as z:assert z.testzip() is None
print("Verified 33 pages and archive with both files")
