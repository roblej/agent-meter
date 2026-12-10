#!/bin/zsh

set -euo pipefail

REPOSITORY="${AGENT_METER_REPOSITORY:-roblej/agent-meter}"
VERSION="${AGENT_METER_VERSION:-latest}"
INSTALL_DIRECTORY="${AGENT_METER_INSTALL_DIRECTORY:-$HOME/Applications}"
SKIP_LAUNCH="${AGENT_METER_SKIP_LAUNCH:-0}"
APP_NAME="AgentMeter.app"
TEMP_DIRECTORY="$(mktemp -d "${TMPDIR:-/tmp}/agent-meter-install.XXXXXX")"
MOUNT_DIRECTORY="$TEMP_DIRECTORY/mounted"
MOUNTED=0

cleanup() {
    if [[ "$MOUNTED" == "1" ]] && ! hdiutil detach "$MOUNT_DIRECTORY" >/dev/null; then
        return
    fi
    rm -rf "$TEMP_DIRECTORY"
}
trap cleanup EXIT INT TERM

for command in curl ditto hdiutil; do
    if ! command -v "$command" >/dev/null 2>&1; then
        echo "필요한 명령을 찾지 못했습니다: $command" >&2
        exit 1
    fi
done

if [[ "$VERSION" == "latest" ]]; then
    DOWNLOAD_URL="https://github.com/$REPOSITORY/releases/latest/download"
else
    DOWNLOAD_URL="https://github.com/$REPOSITORY/releases/download/$VERSION"
fi

DMG_PATH="$TEMP_DIRECTORY/AgentMeter-mac.dmg"
APP_DIRECTORY="$MOUNT_DIRECTORY"

echo "Agent Meter 바이너리를 내려받는 중…"
if HTTP_STATUS="$(curl --fail --silent --location --write-out '%{http_code}' "$DOWNLOAD_URL/AgentMeter-mac.dmg" --output "$DMG_PATH")"; then
    mkdir -p "$MOUNT_DIRECTORY"
    hdiutil attach -readonly -nobrowse -mountpoint "$MOUNT_DIRECTORY" "$DMG_PATH" >/dev/null
    MOUNTED=1
elif [[ "$HTTP_STATUS" == "404" ]]; then
    APP_DIRECTORY="$TEMP_DIRECTORY/extracted"
    mkdir -p "$APP_DIRECTORY"
    ARCHIVE_PATH="$TEMP_DIRECTORY/AgentMeter.zip"
    curl --fail --silent --show-error --location "$DOWNLOAD_URL/AgentMeter.zip" --output "$ARCHIVE_PATH"
    ditto -x -k "$ARCHIVE_PATH" "$APP_DIRECTORY"
else
    echo "릴리스 다운로드를 실패했습니다: $DOWNLOAD_URL" >&2
    exit 1
fi

SOURCE_APP="$APP_DIRECTORY/$APP_NAME"
if [[ ! -d "$SOURCE_APP" ]]; then
    echo "다운로드한 아카이브에서 $APP_NAME을 찾지 못했습니다." >&2
    exit 1
fi

DESTINATION_APP="$INSTALL_DIRECTORY/$APP_NAME"

if [[ -d "$DESTINATION_APP" ]] && pgrep -x AgentMeter >/dev/null 2>&1; then
    osascript -e 'tell application "Agent Meter" to quit' >/dev/null 2>&1 || true
    sleep 1
fi

mkdir -p "$INSTALL_DIRECTORY"
rm -rf "$DESTINATION_APP"
ditto --noextattr --norsrc "$SOURCE_APP" "$DESTINATION_APP"
xattr -cr "$DESTINATION_APP" >/dev/null 2>&1 || true
codesign --force --deep --sign - "$DESTINATION_APP" >/dev/null 2>&1 || true

echo "설치 완료: $DESTINATION_APP"
if [[ "$SKIP_LAUNCH" != "1" ]]; then
    open "$DESTINATION_APP"
fi
