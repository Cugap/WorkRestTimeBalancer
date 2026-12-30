#!/usr/bin/env bash
# Собрание WorkRestTimeBalancer.app из self-contained публикации dotnet и
# упаковка в zip для поставки (тикеты 06/07, спека «.app-бандл и поставка»).
#
# Запускается на Linux: все macOS-Сборки собираются кросс-публикацией с Linux
# (инвариант ADR-0015/0016). Скрипту не нужен macOS, .NET или Pillow — он только
# копирует результат публикации, пишет Info.plist и упаковывает zip.
#
# Вызов из CI (ticket 07, job build-macos):
#
#   dotnet publish src/WorkRestTimeBalancer.Desktop/WorkRestTimeBalancer.Desktop.csproj \
#     -c Release -f net10.0 -r osx-arm64 --self-contained true -o dist/macos/publish-arm64
#   build/macos/build_app_bundle.sh \
#     --publish-dir dist/macos/publish-arm64 \
#     --output-dir dist/release \
#     --version "$VERSION" \
#     --build-number "$GITHUB_RUN_NUMBER" \
#     --rid osx-arm64
#
# Аргументы:
#   --publish-dir   каталог результата dotnet publish -r osx-<arch> --self-contained true
#   --output-dir    каталог, куда положить zip (создаётся)
#   --version       версия приложения x.y.z -> CFBundleShortVersionString
#   --build-number  номер сборки (GITHUB_RUN_NUMBER) -> CFBundleVersion
#   --rid           osx-arm64 или osx-x64; определяет имя архива …-macos-<arch>.zip
#   --icns          путь к AppIcon.icns (по умолчанию src/.../Assets/AppIcon.icns)
#
# Результат: <output-dir>/work_rest_time_balancer-<version>-build.<n>-macos-<arch>.zip,
# в корне архива — WorkRestTimeBalancer.app (именование как у Windows/Linux в check.yml).
# Бандл unsigned (как Windows без Authenticode): Gatekeeper требует right-click → Open.

set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "${script_dir}/../.." && pwd)"

usage() {
    sed -n '2,30p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
}

publish_dir=""
output_dir=""
version=""
build_number=""
rid=""
icns=""

while [ $# -gt 0 ]; do
    case "$1" in
        --publish-dir)  publish_dir="$2"; shift 2 ;;
        --output-dir)   output_dir="$2"; shift 2 ;;
        --version)      version="$2"; shift 2 ;;
        --build-number) build_number="$2"; shift 2 ;;
        --rid)          rid="$2"; shift 2 ;;
        --icns)         icns="$2"; shift 2 ;;
        -h|--help)      usage; exit 0 ;;
        *) echo "Неизвестный аргумент: $1" >&2; usage >&2; exit 2 ;;
    esac
done

for pair in "publish-dir:${publish_dir}" "output-dir:${output_dir}" \
            "version:${version}" "build-number:${build_number}" "rid:${rid}"; do
    name="${pair%%:*}"
    value="${pair#*:}"
    if [ -z "${value}" ]; then
        echo "Не задан обязательный аргумент --${name}." >&2
        usage >&2
        exit 2
    fi
done

if [[ ! "${version}" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Некорректная версия '${version}': ожидается x.y.z." >&2
    exit 2
fi
if [[ ! "${build_number}" =~ ^[0-9]+$ ]]; then
    echo "Некорректный номер сборки '${build_number}': ожидается целое число." >&2
    exit 2
fi
case "${rid}" in
    osx-arm64|osx-x64) arch="${rid#osx-}" ;;
    *) echo "Неподдерживаемый --rid '${rid}': ожидаются osx-arm64 или osx-x64." >&2; exit 2 ;;
esac

if [ ! -d "${publish_dir}" ]; then
    echo "Каталог публикации не найден: ${publish_dir}" >&2
    exit 1
fi
host_binary_name="work_rest_time_balancer"
if [ ! -f "${publish_dir}/${host_binary_name}" ]; then
    echo "В публикации не найден бинарник приложения: ${publish_dir}/${host_binary_name}" >&2
    exit 1
fi
if [ -z "${icns}" ]; then
    icns="${repo_root}/src/WorkRestTimeBalancer.App/Assets/AppIcon.icns"
fi
if [ ! -f "${icns}" ]; then
    echo "AppIcon.icns не найден: ${icns}" >&2
    echo "Сгенерируйте его: python3 build/macos/make_icns.py" >&2
    exit 1
fi

staging="$(mktemp -d "${TMPDIR:-/tmp}/wrtb-app-bundle.XXXXXX")"
cleanup() { rm -rf "${staging}"; }
trap cleanup EXIT

app_dir="${staging}/WorkRestTimeBalancer.app"
contents="${app_dir}/Contents"
mkdir -p "${contents}/MacOS" "${contents}/Resources"

# Вся self-contained публикация (бинарник, рантайм, Avalonia.Native, Skia и
# прочие нативные библиотеки по RID) живёт в Contents/MacOS.
cp -a "${publish_dir}/." "${contents}/MacOS/"
chmod 755 "${contents}/MacOS/${host_binary_name}"

cat > "${contents}/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>CFBundleIdentifier</key>
	<string>com.cugap.work-rest-time-balancer</string>
	<key>CFBundleName</key>
	<string>WorkRestTimeBalancer</string>
	<key>CFBundleExecutable</key>
	<string>${host_binary_name}</string>
	<key>CFBundleIconFile</key>
	<string>AppIcon</string>
	<key>CFBundlePackageType</key>
	<string>APPL</string>
	<key>CFBundleInfoDictionaryVersion</key>
	<string>6.0</string>
	<key>CFBundleShortVersionString</key>
	<string>${version}</string>
	<key>CFBundleVersion</key>
	<string>${build_number}</string>
	<key>LSUIElement</key>
	<false/>
</dict>
</plist>
PLIST

cp "${icns}" "${contents}/Resources/AppIcon.icns"

mkdir -p "${output_dir}"
output_dir="$(cd "${output_dir}" && pwd)"
archive="work_rest_time_balancer-${version}-build.${build_number}-macos-${arch}.zip"
zip_path="${output_dir}/${archive}"
rm -f "${zip_path}"

# -X — без лишних unix-атрибутов и AppleDouble; -r — рекурсивно. Путь внутри
# архива задаётся именем каталога в staging, поэтому в корне архива ровно
# WorkRestTimeBalancer.app без ведущего каталога. Исполняемый бит сохраняется
# zip в external_attr (проверяется ниже).
(cd "${staging}" && zip -X -r -q "${zip_path}" WorkRestTimeBalancer.app)

# Самопроверка: корень архива, исполняемый бит бинарника, валидность Info.plist.
python3 - "${zip_path}" "${version}" "${build_number}" <<'PY'
import plistlib
import sys
import zipfile

zip_path, version, build_number = sys.argv[1], sys.argv[2], sys.argv[3]
root = "WorkRestTimeBalancer.app"
failures = []

with zipfile.ZipFile(zip_path) as zf:
    names = zf.namelist()
    if not names:
        failures.append("архив пуст")
    bad = [n for n in names if n != root and not n.startswith(root + "/")]
    if bad:
        failures.append(f"вне корня {root}/: {bad[:5]}")
    if any("__MACOSX" in n for n in names):
        failures.append("в архиве есть __MACOSX")

    host = f"{root}/Contents/MacOS/work_rest_time_balancer"
    info = zf.getinfo(host) if host in names else None
    if info is None:
        failures.append(f"нет бинарника {host}")
    elif not (info.external_attr >> 16) & 0o111:
        failures.append(f"у {host} не выставлен исполняемый бит")

    plist_name = f"{root}/Contents/Info.plist"
    plist = plistlib.loads(zf.read(plist_name))
    expected = {
        "CFBundleIdentifier": "com.cugap.work-rest-time-balancer",
        "CFBundleName": "WorkRestTimeBalancer",
        "CFBundleExecutable": "work_rest_time_balancer",
        "CFBundleIconFile": "AppIcon",
        "CFBundleShortVersionString": version,
        "CFBundleVersion": build_number,
    }
    for key, want in expected.items():
        if plist.get(key) != want:
            failures.append(f"Info.plist: {key} = {plist.get(key)!r}, ожидалось {want!r}")
    if plist.get("LSUIElement") is not False:
        failures.append(f"Info.plist: LSUIElement = {plist.get('LSUIElement')!r}, ожидалось false")
    if f"{root}/Contents/Resources/AppIcon.icns" not in names:
        failures.append("нет Contents/Resources/AppIcon.icns")

if failures:
    for f in failures:
        print(f"ПРОВЕРКА НЕ ПРОЙДЕНА: {f}", file=sys.stderr)
    sys.exit(1)
print("Проверки бандла пройдены: корень архива, бит +x, Info.plist, AppIcon.icns.")
PY

echo "Бандл: ${zip_path} ($(du -h "${zip_path}" | cut -f1))"
