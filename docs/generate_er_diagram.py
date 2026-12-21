# Назначение: Строит диаграмму связей таблиц базы данных.
#!/usr/bin/env python3
"""Write the hand-laid-out InvestmentPortfolio ER diagram."""

from pathlib import Path
import argparse
import subprocess
import tempfile

SVG = '''<svg xmlns="http://www.w3.org/2000/svg" width="1600" height="1120" viewBox="0 0 1600 1120">
<defs><style>
text{font-family:Segoe UI,Arial,sans-serif;fill:#202923}.title{font-size:34px;font-weight:650;letter-spacing:-.5px}.sub{font-size:15px;fill:#647067}.table{fill:#fff;stroke:#cbd4cc;stroke-width:1.5}.head{fill:#edf3ee}.name{font-size:18px;font-weight:650}.ru{font-size:12px;fill:#6b756d}.field{font-size:14px}.type{font-size:12px;fill:#727d74}.badge{font-size:10px;font-weight:700;fill:#45604c}.line{fill:none;stroke:#74877a;stroke-width:1.7}.rel{font-size:12px;fill:#526257}.note{font-size:12px;fill:#5f6b61}
</style></defs>
<rect width="1600" height="1120" fill="#f7f8f6"/>
<text x="64" y="72" class="title">Модель данных</text><text x="64" y="101" class="sub">InvestmentPortfolio · SQLite / EF Core · 5 таблиц · 8 внешних ключей</text>
<!-- relationship routes, deliberately hand placed -->
<path class="line" d="M420 211 H490 V292 H590"/><text class="rel" x="445" y="197">1 — 0..N · владелец</text>
<path class="line" d="M420 257 H515 V338 H590"/><text class="rel" x="444" y="278">0..1 — 0..N · контрагент</text>
<path class="line" d="M1010 292 H1128 V230 H1190"/><text class="rel" x="1030" y="276">1 — 0..N · актив</text>
<path class="line" d="M1010 342 H1080 V636 H1010"/><text class="rel" x="1024" y="365">0..1 — 0..N · заявка</text>
<path class="line" d="M242 360 V520 H390 V636"/><text class="rel" x="250" y="505">1 — 0..N · автор</text>
<path class="line" d="M1350 340 V520 H1120 V636 H1010"/><text class="rel" x="1160" y="505">1 — 0..N · инструмент</text>
<path class="line" d="M242 360 V854 H390 V886"/><text class="rel" x="252" y="834">1 — 0..N · владелец</text>
<path class="line" d="M1350 340 V850 H1120 V886 H1010"/><text class="rel" x="1160" y="834">1 — 0..N · актив</text>
<!-- Users -->
<g transform="translate(80 150)"><rect class="table" width="340" height="210" rx="8"/><path class="head" d="M8 0H332Q340 0 340 8V48H0V8Q0 0 8 0Z"/><text class="name" x="18" y="27">Users</text><text class="ru" x="322" y="27" text-anchor="end">Пользователи</text>
<text class="badge" x="18" y="72">PK</text><text class="field" x="55" y="72">Id</text><text class="type" x="322" y="72" text-anchor="end">INTEGER</text>
<text class="badge" x="18" y="97">UQ</text><text class="field" x="55" y="97">NormalizedUsername</text><text class="type" x="322" y="97" text-anchor="end">TEXT(30)</text>
<text class="field" x="18" y="122">Username</text><text class="type" x="322" y="122" text-anchor="end">TEXT(30)</text><text class="field" x="18" y="147">PasswordHash · PasswordSalt</text><text class="type" x="322" y="147" text-anchor="end">TEXT</text><text class="field" x="18" y="172">IsAdministrator · IsBlocked</text><text class="type" x="322" y="172" text-anchor="end">BOOLEAN</text><text class="field" x="18" y="197">CreatedAt · CashBalance</text><text class="type" x="322" y="197" text-anchor="end">DATETIME · DECIMAL</text></g>
<!-- Transactions -->
<g transform="translate(590 150)"><rect class="table" width="420" height="340" rx="8"/><path class="head" d="M8 0H412Q420 0 420 8V48H0V8Q0 0 8 0Z"/><text class="name" x="18" y="27">Transactions</text><text class="ru" x="402" y="27" text-anchor="end">Операции</text>
<text class="badge" x="18" y="72">PK</text><text class="field" x="55" y="72">Id</text><text class="type" x="402" y="72" text-anchor="end">INTEGER</text>
<text class="badge" x="18" y="97">FK</text><text class="field" x="55" y="97">UserId</text><text class="type" x="402" y="97" text-anchor="end">INTEGER</text>
<text class="badge" x="18" y="122">FK</text><text class="field" x="55" y="122">CounterpartyUserId</text><text class="type" x="402" y="122" text-anchor="end">INTEGER · NULL</text>
<text class="badge" x="18" y="147">FK</text><text class="field" x="55" y="147">AssetId</text><text class="type" x="402" y="147" text-anchor="end">INTEGER</text>
<text class="badge" x="18" y="172">FK</text><text class="field" x="55" y="172">OrderId</text><text class="type" x="402" y="172" text-anchor="end">INTEGER · NULL</text>
<text class="field" x="18" y="197">TradeGroupId</text><text class="type" x="402" y="197" text-anchor="end">GUID · NULL · INDEX</text>
<text class="field" x="18" y="222">Type · Date</text><text class="type" x="402" y="222" text-anchor="end">TEXT · DATETIME</text><text class="field" x="18" y="247">Quantity · Price</text><text class="type" x="402" y="247" text-anchor="end">DECIMAL(18,6)</text><text class="field" x="18" y="272">Commission</text><text class="type" x="402" y="272" text-anchor="end">DECIMAL(18,6)</text><text class="field" x="18" y="297">Comment</text><text class="type" x="402" y="297" text-anchor="end">TEXT(1000)</text>
<text class="note" x="18" y="325">TradeGroupId объединяет две стороны биржевой сделки.</text></g>
<!-- Assets -->
<g transform="translate(1190 150)"><rect class="table" width="330" height="190" rx="8"/><path class="head" d="M8 0H322Q330 0 330 8V48H0V8Q0 0 8 0Z"/><text class="name" x="18" y="27">Assets</text><text class="ru" x="312" y="27" text-anchor="end">Активы</text>
<text class="badge" x="18" y="72">PK</text><text class="field" x="55" y="72">Id</text><text class="type" x="312" y="72" text-anchor="end">INTEGER</text><text class="badge" x="18" y="97">UQ</text><text class="field" x="55" y="97">Ticker</text><text class="type" x="312" y="97" text-anchor="end">TEXT(20)</text><text class="field" x="18" y="122">Name · Type</text><text class="type" x="312" y="122" text-anchor="end">TEXT</text><text class="field" x="18" y="147">Currency</text><text class="type" x="312" y="147" text-anchor="end">TEXT(3)</text><text class="field" x="18" y="172">CurrentPrice</text><text class="type" x="312" y="172" text-anchor="end">DECIMAL(18,6)</text></g>
<!-- Orders -->
<g transform="translate(390 636)"><rect class="table" width="620" height="210" rx="8"/><path class="head" d="M8 0H612Q620 0 620 8V48H0V8Q0 0 8 0Z"/><text class="name" x="18" y="27">ExchangeOrders</text><text class="ru" x="602" y="27" text-anchor="end">Биржевые заявки</text>
<text class="badge" x="18" y="72">PK</text><text class="field" x="55" y="72">Id</text><text class="badge" x="220" y="72">FK</text><text class="field" x="257" y="72">UserId · AssetId</text>
<text class="field" x="18" y="100">Side · Type · Status</text><text class="type" x="602" y="100" text-anchor="end">TEXT ENUMS</text><text class="field" x="18" y="128">Quantity · RemainingQuantity</text><text class="type" x="602" y="128" text-anchor="end">DECIMAL(18,6)</text><text class="field" x="18" y="156">LimitPrice · ExecutedValue</text><text class="type" x="602" y="156" text-anchor="end">DECIMAL(18,6) · NULLABLE</text><text class="field" x="18" y="184">CommissionPaid · CreatedAt</text><text class="type" x="602" y="184" text-anchor="end">DECIMAL · DATETIME</text></g>
<!-- Targets -->
<g transform="translate(390 886)"><rect class="table" width="620" height="150" rx="8"/><path class="head" d="M8 0H612Q620 0 620 8V48H0V8Q0 0 8 0Z"/><text class="name" x="18" y="27">PortfolioTargets</text><text class="ru" x="602" y="27" text-anchor="end">Целевые доли</text>
<text class="badge" x="18" y="78">PK</text><text class="field" x="55" y="78">Id</text><text class="badge" x="220" y="78">FK</text><text class="badge" x="257" y="78">UQ</text><text class="field" x="294" y="78">UserId</text><text class="badge" x="220" y="106">FK</text><text class="badge" x="257" y="106">UQ</text><text class="field" x="294" y="106">AssetId</text><text class="field" x="18" y="132">TargetAllocationPercent · DECIMAL(5,2) · (UserId, AssetId) уникальна</text></g>
<text class="note" x="64" y="1080">PK — первичный ключ · FK — внешний ключ · UQ — уникальный индекс · связи показывают обязательность и кратность</text>
</svg>'''


def main() -> None:
    parser = argparse.ArgumentParser(description="Generate the project ER diagram")
    parser.add_argument("--png", action="store_true", help="also render PNG using installed Edge")
    args = parser.parse_args()
    output = Path(__file__).resolve().parent / "assets"
    output.mkdir(exist_ok=True)
    svg_path = output / "database-er.svg"
    svg_path.write_text(SVG, encoding="utf-8")
    print(f"SVG: {svg_path}")
    if args.png:
        edge = Path(r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe")
        if not edge.exists():
            edge = Path(r"C:\Program Files\Microsoft\Edge\Application\msedge.exe")
        if not edge.exists():
            raise SystemExit("Edge is required to render the PNG")
        png_path = output / "database-er.png"
        with tempfile.TemporaryDirectory() as profile:
            subprocess.run([str(edge), "--headless=new", "--disable-gpu", "--hide-scrollbars", f"--user-data-dir={profile}", "--window-size=1600,1120", "--force-device-scale-factor=2", f"--screenshot={png_path}", svg_path.as_uri()], check=True, capture_output=True)
        print(f"PNG: {png_path}")


if __name__ == "__main__":
    main()
