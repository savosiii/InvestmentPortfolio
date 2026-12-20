#!/usr/bin/env python3
"""Генератор ER-диаграммы базы данных проекта «Учёт личных инвестиций».

Схема соответствует модели EF Core (миграция ExchangeTrading — последняя):
5 таблиц, 8 внешних ключей. Диаграмма рисуется вручную (Crow's Foot) без
пересечений линий; подписи и ключи берутся из описания ниже.

Запуск:
    python docs/generate_er_diagram.py            # только SVG
    python docs/generate_er_diagram.py --png      # SVG + PNG через Chrome/Edge
"""

from __future__ import annotations

import argparse
import html
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path


# ---------------------------------------------------------------------------
# Геометрия и содержание диаграммы
# ---------------------------------------------------------------------------

WIDTH = 1880
HEIGHT = 1500

TABLE_WIDTH = 450
HEADER_HEIGHT = 60
ROW_HEIGHT = 27
BOTTOM_PADDING = 6
CARD_RADIUS = 12

# Цвета заголовков сущностей
BLUE = "#1D4ED8"
BLUE_TINT = "#EAF2FE"
TEAL = "#0F766E"
TEAL_TINT = "#E3F5F0"
SLATE = "#334155"
SLATE_TINT = "#EDF1F7"
AMBER = "#B45309"
AMBER_TINT = "#FEF3E2"
VIOLET = "#6D28D9"
VIOLET_TINT = "#F1ECFE"

# Цвета линий связей
LINE_OWNER = "#2563EB"
LINE_ASSET = "#0F766E"
LINE_ORDER = "#B45309"
LINE_COUNTERPARTY = "#7C3AED"


def f(value: float) -> str:
    """Компактная запись координаты."""
    text = f"{value:.2f}".rstrip("0").rstrip(".")
    return text or "0"


def esc(value: str) -> str:
    return html.escape(value, quote=True)


TABLES = {
    "users": {
        "name": "Users",
        "ru": "Пользователи",
        "accent": BLUE,
        "tint": BLUE_TINT,
        "x": 44,
        "y": 166,
        "fields": [
            ("PK", "Id", "INTEGER"),
            (None, "Username", "TEXT(30)"),
            ("UQ", "NormalizedUsername", "TEXT(30)"),
            (None, "PasswordHash", "TEXT"),
            (None, "PasswordSalt", "TEXT"),
            (None, "IsAdministrator", "BOOLEAN"),
            (None, "IsBlocked", "BOOLEAN"),
            (None, "CreatedAt", "DATETIME"),
            (None, "CashBalance", "DECIMAL(18,6)"),
        ],
    },
    "assets": {
        "name": "Assets",
        "ru": "Активы",
        "accent": TEAL,
        "tint": TEAL_TINT,
        "x": 1386,
        "y": 219,
        "fields": [
            ("PK", "Id", "INTEGER"),
            ("UQ", "Ticker", "TEXT(20)"),
            (None, "Name", "TEXT(150)"),
            (None, "Type", "TEXT(30)"),
            (None, "Currency", "TEXT(3)"),
            (None, "CurrentPrice", "DECIMAL(18,6)"),
        ],
    },
    "transactions": {
        "name": "Transactions",
        "ru": "Операции",
        "accent": SLATE,
        "tint": SLATE_TINT,
        "x": 715,
        "y": 138,
        "fields": [
            ("PK", "Id", "INTEGER"),
            ("FK", "UserId", "INTEGER"),
            ("FK", "CounterpartyUserId", "INTEGER", True),
            ("FK", "AssetId", "INTEGER"),
            ("FK", "OrderId", "INTEGER", True),
            ("IDX", "TradeGroupId", "TEXT (GUID)", True),
            (None, "Type", "TEXT(10)"),
            (None, "Date", "DATETIME"),
            (None, "Quantity", "DECIMAL(18,6)"),
            (None, "Price", "DECIMAL(18,6)"),
            (None, "Commission", "DECIMAL(18,6)"),
            (None, "Comment", "TEXT(1000)"),
        ],
    },
    "orders": {
        "name": "ExchangeOrders",
        "ru": "Биржевые заявки",
        "accent": AMBER,
        "tint": AMBER_TINT,
        "x": 715,
        "y": 636,
        "fields": [
            ("PK", "Id", "INTEGER"),
            ("FK", "UserId", "INTEGER"),
            ("FK", "AssetId", "INTEGER"),
            (None, "Side", "TEXT(10)"),
            (None, "Type", "TEXT(10)"),
            (None, "Status", "TEXT(20)"),
            (None, "Quantity", "DECIMAL(18,6)"),
            (None, "RemainingQuantity", "DECIMAL(18,6)"),
            (None, "LimitPrice", "DECIMAL(18,6)", True),
            (None, "ExecutedValue", "DECIMAL(18,6)"),
            (None, "CommissionPaid", "DECIMAL(18,6)"),
            (None, "CreatedAt", "DATETIME"),
        ],
    },
    "targets": {
        "name": "PortfolioTargets",
        "ru": "Целевые доли",
        "accent": VIOLET,
        "tint": VIOLET_TINT,
        "x": 715,
        "y": 1116,
        "fields": [
            ("PK", "Id", "INTEGER"),
            (("FK", "UQ"), "UserId", "INTEGER"),
            (("FK", "UQ"), "AssetId", "INTEGER"),
            (None, "TargetAllocationPercent", "DECIMAL(5,2)"),
        ],
    },
}


def table_height(table: dict) -> int:
    return HEADER_HEIGHT + len(table["fields"]) * ROW_HEIGHT + BOTTOM_PADDING


def row_center(table: dict, index: int) -> float:
    return table["y"] + HEADER_HEIGHT + ROW_HEIGHT * index + ROW_HEIGHT / 2


BADGES = {
    "PK": ("#FEF3C7", "#F59E0B", "#92400E", 30),
    "FK": ("#DBEAFE", "#60A5FA", "#1D4ED8", 30),
    "UQ": ("#DCFCE7", "#4ADE80", "#166534", 30),
    "IDX": ("#E2E8F0", "#CBD5E1", "#334155", 34),
}


def badge_svg(x: float, y: float, label: str) -> str:
    fill, stroke, text, width = BADGES[label]
    cx = x + width / 2
    cy = y + 10
    return (
        f'<rect x="{f(x)}" y="{f(y)}" width="{width}" height="20" rx="5" '
        f'fill="{fill}" stroke="{stroke}" stroke-width="1"/>'
        f'<text x="{f(cx)}" y="{f(cy + 3.7)}" text-anchor="middle" '
        f'font-family="Segoe UI, Arial, sans-serif" font-size="10.5" '
        f'font-weight="700" letter-spacing="0.3" fill="{text}">{esc(label)}</text>'
    )


def render_table(table: dict) -> str:
    x, y, w = table["x"], table["y"], TABLE_WIDTH
    h = table_height(table)
    accent, tint = table["accent"], table["tint"]
    parts = [
        f'<g id="table-{table["name"].lower()}">',
        f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{CARD_RADIUS}" '
        f'fill="#FFFFFF" stroke="#D3DDE9" stroke-width="1.4" filter="url(#cardShadow)"/>',
        f'<path d="M {x},{y + HEADER_HEIGHT} L {x},{y + CARD_RADIUS} '
        f'Q {x},{y} {x + CARD_RADIUS},{y} L {x + w - CARD_RADIUS},{y} '
        f'Q {x + w},{y} {x + w},{y + CARD_RADIUS} L {x + w},{y + HEADER_HEIGHT} Z" '
        f'fill="{tint}"/>',
        f'<line x1="{x + 1}" y1="{y + HEADER_HEIGHT}" x2="{x + w - 1}" y2="{y + HEADER_HEIGHT}" '
        f'stroke="{accent}" stroke-opacity="0.16" stroke-width="1"/>',
        f'<text x="{x + 20}" y="{y + 29}" font-family="Segoe UI, Arial, sans-serif" '
        f'font-size="21.5" font-weight="600" fill="{accent}">{esc(table["name"])}</text>',
        f'<text x="{x + 20}" y="{y + 49}" font-family="Segoe UI, Arial, sans-serif" '
        f'font-size="13.5" font-weight="500" fill="{accent}" fill-opacity="0.82">'
        f'{esc(table["ru"])}</text>',
        f'<text x="{x + w - 18}" y="{y + 34}" text-anchor="end" '
        f'font-family="Segoe UI, Arial, sans-serif" font-size="12" font-weight="600" '
        f'fill="{accent}" fill-opacity="0.7">{len(table["fields"])} '
        f'{plural_fields(len(table["fields"]))}</text>',
    ]

    for index, field in enumerate(table["fields"]):
        badges, name, type_name = field[0], field[1], field[2]
        nullable = len(field) > 3 and field[3]
        cy = row_center(table, index)

        if badges is not None:
            badge_list = list(badges) if isinstance(badges, tuple) else [badges]
            bx = x + 16
            for badge in badge_list:
                parts.append(badge_svg(bx, cy - 10, badge))
                bx += BADGES[badge][3] + 4

        weight = "600" if badges is not None else "400"
        parts.append(
            f'<text x="{x + 100}" y="{f(cy + 5.5)}" font-family="Segoe UI, Arial, sans-serif" '
            f'font-size="16.5" font-weight="{weight}" fill="#172033">{esc(name)}</text>'
        )

        type_x = x + w - 16
        type_svg = (
            f'<tspan fill="#64748B">{esc(type_name)}</tspan>'
        )
        if nullable:
            type_svg += (
                f'<tspan fill="#94A3B8"> · </tspan>'
                f'<tspan fill="#B45309" font-weight="700">NULL</tspan>'
            )
        parts.append(
            f'<text x="{f(type_x)}" y="{f(cy + 5)}" text-anchor="end" '
            f'font-family="Consolas, \'Cascadia Mono\', monospace" font-size="14" '
            f'fill="#64748B">{type_svg}</text>'
        )

        if index < len(table["fields"]) - 1:
            line_y = y + HEADER_HEIGHT + (index + 1) * ROW_HEIGHT
            parts.append(
                f'<line x1="{x + 14}" y1="{line_y}" x2="{x + w - 14}" y2="{line_y}" '
                f'stroke="#EEF2F7" stroke-width="1"/>'
            )

    # Рамка рисуется последней, чтобы заголовок не перекрывал скруглённые углы.
    parts.append(
        f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{CARD_RADIUS}" '
        f'fill="none" stroke="#D3DDE9" stroke-width="1.4"/>'
    )
    parts.append("</g>")
    return "\n".join(parts)


def plural_fields(count: int) -> str:
    if count % 10 == 1 and count % 100 != 11:
        return "поле"
    if count % 10 in (2, 3, 4) and count % 100 not in (12, 13, 14):
        return "поля"
    return "полей"


# ---------------------------------------------------------------------------
# Линии связей и нотация Crow's Foot
# ---------------------------------------------------------------------------


def rounded_path(points: list[tuple[float, float]], radius: float = 12) -> str:
    """Ортогональный путь со скруглёнными углами."""
    if len(points) == 2:
        (x1, y1), (x2, y2) = points
        return f"M {f(x1)} {f(y1)} L {f(x2)} {f(y2)}"

    out = [f"M {f(points[0][0])} {f(points[0][1])}"]
    for i in range(1, len(points) - 1):
        px, py = points[i]
        ax, ay = points[i - 1]
        bx, by = points[i + 1]
        v1x, v1y = ax - px, ay - py
        v2x, v2y = bx - px, by - py
        len1, len2 = abs(v1x) + abs(v1y), abs(v2x) + abs(v2y)
        r = min(radius, len1 / 2, len2 / 2)
        p1x, p1y = px + v1x / len1 * r, py + v1y / len1 * r
        p2x, p2y = px + v2x / len2 * r, py + v2y / len2 * r
        out.append(f"L {f(p1x)} {f(p1y)} Q {f(px)} {f(py)} {f(p2x)} {f(p2y)}")
    out.append(f"L {f(points[-1][0])} {f(points[-1][1])}")
    return " ".join(out)


def symbol_group(x: float, y: float, dx: float, dy: float, kind: str, color: str) -> str:
    """Символы кардинальности у края сущности.

    (x, y) — точка на границе таблицы; (dx, dy) — единичное направление
    вдоль линии от сущности наружу.
    kind: one | zero_one | zero_many.
    """
    nx, ny = -dy, dx
    parts: list[str] = []

    def point(d: float, offset: float = 0.0) -> tuple[float, float]:
        return x + dx * d + nx * offset, y + dy * d + ny * offset

    def tick(d: float, half: float = 10.0) -> None:
        x1, y1 = point(d, -half)
        x2, y2 = point(d, half)
        parts.append(
            f'<line x1="{f(x1)}" y1="{f(y1)}" x2="{f(x2)}" y2="{f(y2)}" '
            f'stroke="{color}" stroke-width="2.4" stroke-linecap="round"/>'
        )

    def optional_circle(d: float) -> None:
        cx, cy = point(d)
        parts.append(
            f'<circle cx="{f(cx)}" cy="{f(cy)}" r="6.2" fill="#FFFFFF" '
            f'stroke="{color}" stroke-width="2.2"/>'
        )

    if kind == "one":
        tick(9)
        tick(18)
    elif kind == "zero_one":
        optional_circle(12)
        tick(26)
    elif kind == "zero_many":
        apex_x, apex_y = point(23)
        for offset in (-9.5, 0.0, 9.5):
            sx, sy = point(0, offset)
            parts.append(
                f'<line x1="{f(sx)}" y1="{f(sy)}" x2="{f(apex_x)}" y2="{f(apex_y)}" '
                f'stroke="{color}" stroke-width="2.4" stroke-linecap="round"/>'
            )
        optional_circle(36)
    else:
        raise ValueError(kind)

    return "\n".join(parts)


def relationship(
    points: list[tuple[float, float]],
    child_point: tuple[float, float],
    child_dir: tuple[float, float],
    child_kind: str,
    parent_point: tuple[float, float],
    parent_dir: tuple[float, float],
    parent_kind: str,
    color: str,
    dashed: bool = False,
) -> str:
    dash = ' stroke-dasharray="8 6"' if dashed else ""
    parts = [
        f'<path d="{rounded_path(points)}" fill="none" stroke="{color}" '
        f'stroke-width="2.4" stroke-linejoin="round" stroke-linecap="butt"{dash}/>'
    ]
    parts.append(symbol_group(*child_point, *child_dir, child_kind, color))
    parts.append(symbol_group(*parent_point, *parent_dir, parent_kind, color))
    return "\n".join(parts)


def label_svg(
    x: float,
    y: float,
    main: str,
    sub: str,
    color: str,
    *,
    anchor: str = "middle",
    placement: str = "above",
) -> str:
    """Двухстрочная подпись связи.

    placement: above | below — для горизонтальных линий (y — координата линии);
               right — для вертикальной линии (x — координата линии, y — середина).
    """
    if placement == "above":
        main_y, sub_y = y - 22, y - 7
    elif placement == "below":
        main_y, sub_y = y + 22, y + 37
    elif placement == "right":
        main_y, sub_y = y - 2, y + 14
    else:
        raise ValueError(placement)

    return (
        f'<text x="{f(x)}" y="{f(main_y)}" text-anchor="{anchor}" '
        f'font-family="Segoe UI, Arial, sans-serif" font-size="14" font-weight="600" '
        f'fill="{color}">{esc(main)}</text>\n'
        f'<text x="{f(x)}" y="{f(sub_y)}" text-anchor="{anchor}" '
        f'font-family="Segoe UI, Arial, sans-serif" font-size="12" font-weight="400" '
        f'fill="#64748B">{esc(sub)}</text>'
    )


def render_relationships() -> tuple[str, str]:
    users, assets = TABLES["users"], TABLES["assets"]
    tx, orders, targets = TABLES["transactions"], TABLES["orders"], TABLES["targets"]

    users_right = users["x"] + TABLE_WIDTH
    users_bottom = users["y"] + table_height(users)
    assets_left = assets["x"]
    assets_bottom = assets["y"] + table_height(assets)
    tx_left, tx_right, tx_top, tx_bottom = (
        tx["x"], tx["x"] + TABLE_WIDTH, tx["y"], tx["y"] + table_height(tx)
    )
    tx_center = tx["x"] + TABLE_WIDTH / 2
    orders_left, orders_right = orders["x"], orders["x"] + TABLE_WIDTH
    orders_top, orders_bottom = orders["y"], orders["y"] + table_height(orders)
    targets_left, targets_right = targets["x"], targets["x"] + TABLE_WIDTH
    targets_top = targets["y"]

    lines: list[str] = []

    # 1. Users.Id → Transactions.UserId (владелец операции)
    y = row_center(tx, 1)
    lines.append(relationship([(users_right, y), (tx_left, y)],
                              (tx_left, y), (-1, 0), "zero_many",
                              (users_right, y), (1, 0), "one", LINE_OWNER))

    # 2. Users.Id → Transactions.CounterpartyUserId (контрагент, NULL)
    y5 = row_center(tx, 2)
    y_port = 345.0
    elbow_x = tx_left - 43
    lines.append(relationship(
        [(tx_left, y5), (elbow_x, y5), (elbow_x, y_port), (users_right, y_port)],
        (tx_left, y5), (-1, 0), "zero_many",
        (users_right, y_port), (1, 0), "zero_one", LINE_COUNTERPARTY, dashed=True))

    # 3. Assets.Id → Transactions.AssetId (актив операции)
    y6 = row_center(tx, 3)
    lines.append(relationship([(tx_right, y6), (assets_left, y6)],
                              (tx_right, y6), (1, 0), "zero_many",
                              (assets_left, y6), (-1, 0), "one", LINE_ASSET))

    # 4. ExchangeOrders.Id → Transactions.OrderId (заявка, NULL)
    lines.append(relationship([(tx_center, tx_bottom), (tx_center, orders_top)],
                              (tx_center, tx_bottom), (0, 1), "zero_many",
                              (tx_center, orders_top), (0, -1), "zero_one",
                              LINE_ORDER, dashed=True))

    # 5. Users.Id → ExchangeOrders.UserId (автор заявки)
    o_user_y = row_center(orders, 1)
    x_port = users["x"] + 335
    lines.append(relationship(
        [(x_port, users_bottom), (x_port, o_user_y), (orders_left, o_user_y)],
        (orders_left, o_user_y), (-1, 0), "zero_many",
        (x_port, users_bottom), (0, 1), "one", LINE_OWNER))

    # 6. Assets.Id → ExchangeOrders.AssetId (инструмент заявки)
    o_asset_y = row_center(orders, 2)
    x_port2 = assets["x"] + 174
    lines.append(relationship(
        [(x_port2, assets_bottom), (x_port2, o_asset_y), (orders_right, o_asset_y)],
        (orders_right, o_asset_y), (1, 0), "zero_many",
        (x_port2, assets_bottom), (0, 1), "one", LINE_ASSET))

    # 7. Users.Id → PortfolioTargets.UserId (целевые доли)
    t_user_y = row_center(targets, 1)
    x_port3 = users["x"] + 126
    lines.append(relationship(
        [(x_port3, users_bottom), (x_port3, t_user_y), (targets_left, t_user_y)],
        (targets_left, t_user_y), (-1, 0), "zero_many",
        (x_port3, users_bottom), (0, 1), "one", LINE_OWNER))

    # 8. Assets.Id → PortfolioTargets.AssetId (целевые доли)
    t_asset_y = row_center(targets, 2)
    x_port4 = assets["x"] + 314
    lines.append(relationship(
        [(x_port4, assets_bottom), (x_port4, t_asset_y), (targets_right, t_asset_y)],
        (targets_right, t_asset_y), (1, 0), "zero_many",
        (x_port4, assets_bottom), (0, 1), "one", LINE_ASSET))

    # Подписи связей (над/под горизонтальным участком или справа от вертикального)
    labels: list[str] = [
        label_svg(604.5, y, "UserId · владелец", "ON DELETE RESTRICT", BLUE, placement="above"),
        label_svg(603.0, y_port, "CounterpartyUserId",
                  "контрагент · ON DELETE SET NULL", VIOLET, placement="below"),
        label_svg(1275.5, y6, "AssetId · актив", "ON DELETE RESTRICT", TEAL, placement="above"),
        label_svg(tx_center + 20, (tx_bottom + orders_top) / 2, "OrderId · заявка",
                  "ON DELETE RESTRICT", AMBER, anchor="start", placement="right"),
        label_svg(536.0, o_user_y, "UserId · автор заявки", "ON DELETE RESTRICT", BLUE,
                  placement="above"),
        label_svg(1360.0, o_asset_y, "AssetId · инструмент заявки", "ON DELETE RESTRICT", TEAL,
                  placement="above"),
        label_svg(445.0, t_user_y, "UserId · целевые доли", "ON DELETE CASCADE", BLUE,
                  placement="above"),
        label_svg(1455.0, t_asset_y, "AssetId · целевые доли", "ON DELETE CASCADE", TEAL,
                  placement="above"),
    ]
    return "\n".join(lines), "\n".join(labels)


# ---------------------------------------------------------------------------
# Заголовок, легенда и примечания
# ---------------------------------------------------------------------------


def render_header() -> str:
    pill_w, pill_h, pill_y = 290, 40, 40
    pill_x = WIDTH - 44 - pill_w
    return "\n".join([
        '<text x="44" y="66" font-family="Segoe UI, Arial, sans-serif" font-size="34" '
        'font-weight="700" fill="#0F172A">ER-диаграмма базы данных</text>',
        '<text x="44" y="101" font-family="Segoe UI, Arial, sans-serif" font-size="16.5" '
        'font-weight="400" fill="#64748B">Учёт личных инвестиций  ·  SQLite  ·  EF Core 8  ·  '
        'логическая модель</text>',
        f'<rect x="{pill_x}" y="{pill_y}" width="{pill_w}" height="{pill_h}" rx="20" '
        f'fill="#FFFFFF" stroke="#D3DDE9" stroke-width="1.4"/>',
        f'<text x="{pill_x + pill_w / 2}" y="{pill_y + 25.5}" text-anchor="middle" '
        f'font-family="Segoe UI, Arial, sans-serif" font-size="14.5" font-weight="600" '
        f'fill="{BLUE}">5 таблиц  ·  8 внешних ключей</text>',
    ])


def legend_text(x: float, y: float, text: str, *, color: str = "#475569",
                size: float = 13.5, weight: str = "400") -> str:
    return (
        f'<text x="{f(x)}" y="{f(y)}" font-family="Segoe UI, Arial, sans-serif" '
        f'font-size="{size}" font-weight="{weight}" fill="{color}">{esc(text)}</text>'
    )


def render_footer() -> str:
    parts = [
        f'<line x1="44" y1="1320" x2="{WIDTH - 44}" y2="1320" stroke="#D6DEE8" stroke-width="1.2"/>',
        f'<text x="44" y="1348" font-family="Segoe UI, Arial, sans-serif" font-size="12.5" '
        f'font-weight="700" letter-spacing="1.3" fill="#64748B">ОБОЗНАЧЕНИЯ</text>',
        f'<line x1="1034" y1="1334" x2="1034" y2="1470" stroke="#DDE5EE" stroke-width="1.2"/>',
        f'<text x="1064" y="1348" font-family="Segoe UI, Arial, sans-serif" font-size="12.5" '
        f'font-weight="700" letter-spacing="1.3" fill="#64748B">ПРИМЕЧАНИЯ</text>',
    ]

    sample_color = "#475569"
    # Строка 1: кардинальность и тип линии.
    y1 = 1380.0
    parts.append(f'<line x1="44" y1="{y1}" x2="112" y2="{y1}" stroke="{sample_color}" stroke-width="2.4"/>')
    parts.append(symbol_group(44, y1, 1, 0, "zero_many", sample_color))
    parts.append(legend_text(122, y1 + 4.8, "0..N — ноль или много"))

    parts.append(f'<line x1="300" y1="{y1}" x2="348" y2="{y1}" stroke="{sample_color}" stroke-width="2.4"/>')
    parts.append(symbol_group(300, y1, 1, 0, "one", sample_color))
    parts.append(legend_text(360, y1 + 4.8, "1 — ровно один"))

    parts.append(f'<line x1="478" y1="{y1}" x2="536" y2="{y1}" stroke="{sample_color}" stroke-width="2.4"/>')
    parts.append(symbol_group(478, y1, 1, 0, "zero_one", sample_color))
    parts.append(legend_text(546, y1 + 4.8, "0..1 — ноль или один"))

    parts.append(
        f'<line x1="712" y1="{y1}" x2="770" y2="{y1}" stroke="{sample_color}" '
        f'stroke-width="2.4" stroke-dasharray="8 6"/>'
    )
    parts.append(legend_text(780, y1 + 4.8, "пунктир — необязательный FK (NULL)"))

    # Строка 2: бейджи ключей и пометка NULL.
    y2 = 1412.0
    def badge_at(x: float, label: str) -> float:
        parts.append(badge_svg(x, y2, label))
        return x + BADGES[label][3] + 8

    bx = 44.0
    bx = badge_at(bx, "PK")
    parts.append(legend_text(bx, y2 + 14.5, "первичный ключ", size=13))
    bx = 190.0
    bx = badge_at(bx, "FK")
    parts.append(legend_text(bx, y2 + 14.5, "внешний ключ", size=13))
    bx = 334.0
    bx = badge_at(bx, "UQ")
    parts.append(legend_text(bx, y2 + 14.5, "уникальный индекс", size=13))
    bx = 500.0
    bx = badge_at(bx, "IDX")
    parts.append(legend_text(bx, y2 + 14.5, "обычный индекс", size=13))
    parts.append(
        f'<text x="666" y="{y2 + 14.5}" font-family="Segoe UI, Arial, sans-serif" font-size="13" '
        f'fill="#475569"><tspan fill="#B45309" font-weight="700">NULL</tspan>'
        f' — поле может быть пустым; иначе NOT NULL</text>'
    )

    # Примечания справа.
    notes = [
        ("• ", "TradeGroupId — не внешний ключ: общий GUID пары операций одной сделки."),
        ("• ", "Перечисления хранятся строками (TEXT): Transaction.Type и Order.Side — Buy/Sell;"),
        ("", "Order.Type — Market/Limit; Order.Status — Open/PartiallyFilled/Filled/Cancelled;"),
        ("", "Asset.Type — Stock/Bond/Fund/Currency/Cryptocurrency/Other."),
        ("• ", "CashBalance по умолчанию = 1 000 000. В SQLite DECIMAL, DATETIME и GUID хранятся как TEXT, BOOLEAN — как INTEGER."),
        ("• ", "UQ у PortfolioTargets — составной (UserId, AssetId). Остальные обычные индексы не показаны."),
    ]
    for index, (bullet, text) in enumerate(notes):
        y = 1376 + index * 18.5
        inner = ""
        if bullet:
            inner += f'<tspan fill="{BLUE}">{esc(bullet)}</tspan>'
        inner += f'<tspan fill="#475569">{esc(text)}</tspan>'
        parts.append(
            f'<text x="1064" y="{f(y)}" font-family="Segoe UI, Arial, sans-serif" font-size="13" '
            f'fill="#475569">{inner}</text>'
        )
    return "\n".join(parts)


def render_svg() -> str:
    lines_svg, labels_svg = render_relationships()
    tables_svg = "\n".join(render_table(table) for table in TABLES.values())
    return "\n".join([
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{WIDTH}" height="{HEIGHT}" '
        f'viewBox="0 0 {WIDTH} {HEIGHT}" role="img" aria-labelledby="er-title er-desc">',
        '<title id="er-title">ER-диаграмма базы данных — Учёт личных инвестиций</title>',
        '<desc id="er-desc">Пять таблиц SQLite: Users, Assets, Transactions, ExchangeOrders, '
        'PortfolioTargets; восемь внешних ключей в нотации Crow\'s Foot. Схема без пересечений линий.</desc>',
        '<defs>',
        '<linearGradient id="bg" x1="0" y1="0" x2="0" y2="1">'
        '<stop offset="0" stop-color="#F9FBFD"/><stop offset="1" stop-color="#EEF3F9"/>'
        '</linearGradient>',
        '<filter id="cardShadow" x="-8%" y="-8%" width="116%" height="118%">'
        '<feDropShadow dx="0" dy="3" stdDeviation="4" flood-color="#0F172A" flood-opacity="0.09"/>'
        '</filter>',
        '</defs>',
        f'<rect width="{WIDTH}" height="{HEIGHT}" fill="url(#bg)"/>',
        render_header(),
        f'<g id="relationships">\n{lines_svg}\n</g>',
        f'<g id="tables">\n{tables_svg}\n</g>',
        f'<g id="relationship-labels">\n{labels_svg}\n</g>',
        render_footer(),
        '</svg>',
        '',
    ])


# ---------------------------------------------------------------------------
# Растеризация SVG → PNG
# ---------------------------------------------------------------------------


def find_browser() -> str | None:
    candidates = [
        shutil.which("chrome"),
        shutil.which("msedge"),
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    ]
    for candidate in candidates:
        if candidate and Path(candidate).is_file():
            return candidate
    return None


def render_png(svg_path: Path, png_path: Path, scale: float = 2.0) -> bool:
    browser = find_browser()
    if browser is None:
        print("PNG не создан: не найден Chrome или Edge. Откройте SVG в браузере.", file=sys.stderr)
        return False

    with tempfile.TemporaryDirectory(prefix="er-diagram-") as profile:
        command = [
            browser,
            "--headless=new",
            "--disable-gpu",
            "--hide-scrollbars",
            "--no-first-run",
            "--no-default-browser-check",
            "--disable-extensions",
            f"--user-data-dir={profile}",
            f"--window-size={WIDTH},{HEIGHT}",
            f"--force-device-scale-factor={scale:g}",
            f"--screenshot={png_path.resolve()}",
            svg_path.resolve().as_uri(),
        ]
        result = subprocess.run(command, capture_output=True, text=True, timeout=90)
        if result.returncode != 0 or not png_path.exists():
            print(result.stderr[-2000:], file=sys.stderr)
            print(f"Не удалось отрисовать PNG (код {result.returncode}).", file=sys.stderr)
            return False
    return True


def main() -> None:
    parser = argparse.ArgumentParser(description="Генератор ER-диаграммы InvestmentPortfolio")
    parser.add_argument("--out", default=str(Path(__file__).resolve().parent / "assets"))
    parser.add_argument("--png", action="store_true", help="также отрисовать PNG (нужен Chrome/Edge)")
    parser.add_argument("--scale", type=float, default=2.0, help="масштаб PNG (по умолчанию 2)")
    args = parser.parse_args()

    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    svg_path = out_dir / "database-er.svg"
    svg_path.write_text(render_svg(), encoding="utf-8")
    print(f"SVG: {svg_path}")

    if args.png:
        png_path = out_dir / "database-er.png"
        if render_png(svg_path, png_path, args.scale):
            print(f"PNG: {png_path}")
        else:
            raise SystemExit(1)


if __name__ == "__main__":
    main()
