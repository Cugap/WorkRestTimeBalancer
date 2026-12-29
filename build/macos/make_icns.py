#!/usr/bin/env python3
"""Генератор AppIcon.icns для бандла WorkRestTimeBalancer.app.

Запускается на Linux (sips/iconutil на Linux отсутствуют). Контейнер ICNS
содержит PNG-потоки напрямую в типах ic07/ic08/ic09/ic10/ic11 — это
разрешённый формат, macOS читает такие бандлы без конвертации.

Мастер и отклонение от спеки. Спека (.scratch/macos-support/spec.md) называет
мастером app_icon.png (Android), но он 48x48 — слишком мал для иконки Dock.
Крупнейшие пригодные источники: Assets/tray_icon.png (256x256, RGBA) и
Android ic_launcher.png (192x192, палитра P). Оба — один и тот же логотип;
мастером выбран tray_icon.png: он больше и без квантования палитры. Размеры
512 и 1024 получены апскейлом из 256 (LANCZOS) — стандартная практика,
iconutil делает то же самое с крупнейшим элементом iconset.

Сгенерированный AppIcon.icns коммитится в репозиторий рядом со скриптом,
поэтому CI не нужен Pillow: CI только копирует готовый файл.

Запуск из корня репозитория (или из любой директории — пути считаются от
корня репозитория):

    python3 build/macos/make_icns.py
    python3 build/macos/make_icns.py --master path.png --out path.icns
"""

from __future__ import annotations

import argparse
import struct
import sys
from pathlib import Path

try:
    from PIL import Image
except ImportError:  # pragma: no cover
    sys.exit("Нужен Pillow: pip install pillow (или python3 -m pip install pillow)")

REPO_ROOT = Path(__file__).resolve().parent.parent.parent
DEFAULT_MASTER = REPO_ROOT / "src/WorkRestTimeBalancer.App/Assets/tray_icon.png"
DEFAULT_OUT = REPO_ROOT / "src/WorkRestTimeBalancer.App/Assets/AppIcon.icns"

# Тип записи ICNS -> сторона квадрата в пикселях. PNG-потоки допустимы для
# всех перечисленных типов (ic04..ic14 в новых контейнерах хранят PNG).
ICON_TYPES: list[tuple[str, int]] = [
    ("ic11", 32),    # 16@2x
    ("ic07", 128),   # 128
    ("ic08", 256),   # 256
    ("ic09", 512),   # 512
    ("ic10", 1024),  # 512@2x
]


def build_icns(master_path: Path, out_path: Path) -> list[tuple[str, int, int]]:
    """Собирает .icns из мастера; возвращает [(тип, размер, байт)] для отчёта."""
    with Image.open(master_path) as src:
        base = src.convert("RGBA")
    if base.width != base.height:
        sys.exit(f"Мастер {master_path} не квадратный: {base.size}")

    entries: list[tuple[bytes, bytes]] = []
    report: list[tuple[str, int, int]] = []
    for icon_type, size in ICON_TYPES:
        resized = base.resize((size, size), Image.LANCZOS)
        import io

        buf = io.BytesIO()
        resized.save(buf, format="PNG", optimize=True)
        payload = buf.getvalue()
        # Длина записи включает 8-байтовый заголовок самой записи.
        entry = icon_type.encode("ascii") + struct.pack(">I", 8 + len(payload)) + payload
        entries.append((icon_type.encode("ascii"), payload))
        report.append((icon_type, size, len(payload)))

    body = b"".join(
        icon_type + struct.pack(">I", 8 + len(payload)) + payload
        for icon_type, payload in entries
    )
    container = b"icns" + struct.pack(">I", 8 + len(body)) + body

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_bytes(container)
    return report


def main() -> None:
    parser = argparse.ArgumentParser(description="Генерация AppIcon.icns из PNG-мастера.")
    parser.add_argument("--master", type=Path, default=DEFAULT_MASTER,
                        help="PNG-мастер (по умолчанию Assets/tray_icon.png)")
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT,
                        help="Куда положить .icns (по умолчанию Assets/AppIcon.icns)")
    args = parser.parse_args()

    if not args.master.is_file():
        sys.exit(f"Мастер не найден: {args.master}")

    report = build_icns(args.master, args.out)
    print(f"Мастер: {args.master}")
    print(f"Готово: {args.out} ({args.out.stat().st_size} байт)")
    for icon_type, size, payload_size in report:
        print(f"  {icon_type}: {size}x{size} PNG, {payload_size} байт")


if __name__ == "__main__":
    main()
