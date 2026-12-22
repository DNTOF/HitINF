#!/usr/bin/env bash
# Copyright (C) 2026 DNT_OF
# SPDX-License-Identifier: Apache-2.0
# 下载 SCP:SL 15.0 专用服务器 public-beta 与 0Harmony，仅作编译引用。
# 游戏 Managed 程序集不入库、不打进发布制品。
set -euo pipefail

ROOT="${SCPSL_INSTALL_DIR:-${RUNNER_TEMP:-/tmp}/scpsl-server}"
STEAMCMD_DIR="${STEAMCMD_DIR:-${RUNNER_TEMP:-/tmp}/steamcmd}"
LABAPI_DIR="${LABAPI_DIR:-${RUNNER_TEMP:-/tmp}/labapi}"
BETA="${SCPSL_STEAM_BETA:-public-beta}"
export LABAPI_DIR

if command -v sudo >/dev/null 2>&1; then
  sudo dpkg --add-architecture i386 || true
  sudo apt-get update
  sudo DEBIAN_FRONTEND=noninteractive apt-get install -y \
    libc6:i386 \
    lib32gcc-s1 \
    libstdc++6:i386 \
    ca-certificates \
    curl
fi

mkdir -p "${STEAMCMD_DIR}" "${ROOT}" "${LABAPI_DIR}/dependencies/global"
if [ ! -x "${STEAMCMD_DIR}/steamcmd.sh" ]; then
  curl -fsSL https://steamcdn-a.akamaihd.net/client/installer/steamcmd_linux.tar.gz \
    | tar xz -C "${STEAMCMD_DIR}"
fi

"${STEAMCMD_DIR}/steamcmd.sh" \
  +force_install_dir "${ROOT}" \
  +login anonymous \
  +app_update 996560 -beta "${BETA}" validate \
  +quit

MANAGED="${ROOT}/SCPSL_Data/Managed"
if [ ! -f "${MANAGED}/Assembly-CSharp.dll" ] || [ ! -f "${MANAGED}/LabApi.dll" ]; then
  echo "专用服务器 Managed 目录缺少 Assembly-CSharp.dll 或 LabApi.dll：${MANAGED}" >&2
  exit 1
fi
if [ ! -f "${MANAGED}/Northwood.SCPSL.dll" ]; then
  echo "当前 Managed 目录没有 Northwood.SCPSL.dll，不能按 SCP:SL 15.0 编译。" >&2
  exit 1
fi

python3 - <<'PY'
import hashlib
import io
import os
import urllib.request
import zipfile
from pathlib import Path

url = "https://github.com/pardeike/Harmony/releases/download/v2.3.6.0/Harmony-Fat.2.3.6.0.zip"
expected_zip = "a6460c2dd4712041c83bed0f87eb34fe5f6c7bb332011f43ad9e4eae2ddfdcba"
expected_dll = "ac6680dbd3e00d6b0a1d4e9e214144c77fed274527a6a35162f7e5d99d68c7fb"
req = urllib.request.Request(url, headers={"User-Agent": "HitINF-CI"})
with urllib.request.urlopen(req, timeout=60) as response:
    blob = response.read()
digest = hashlib.sha256(blob).hexdigest()
if digest != expected_zip:
    raise SystemExit(f"Harmony 压缩包 SHA-256 不匹配：{digest}")
with zipfile.ZipFile(io.BytesIO(blob)) as archive:
    data = archive.read("net48/0Harmony.dll")
dll_digest = hashlib.sha256(data).hexdigest()
if dll_digest != expected_dll:
    raise SystemExit(f"0Harmony.dll SHA-256 不匹配：{dll_digest}")
dest = Path(os.environ["LABAPI_DIR"]) / "dependencies" / "global" / "0Harmony.dll"
dest.parent.mkdir(parents=True, exist_ok=True)
dest.write_bytes(data)
print(f"wrote {dest} {len(data)} {dll_digest}")
PY

if [ -f "${ROOT}/steamapps/appmanifest_996560.acf" ]; then
  echo "专用服务器 buildid=$(awk -F'\"' '/"buildid"/ {print $4; exit}' "${ROOT}/steamapps/appmanifest_996560.acf")"
fi

echo "SCPSL_DIR=${MANAGED}"
echo "LABAPI_DIR=${LABAPI_DIR}"
if [ -n "${GITHUB_ENV:-}" ]; then
  echo "SCPSL_DIR=${MANAGED}" >> "${GITHUB_ENV}"
  echo "LABAPI_DIR=${LABAPI_DIR}" >> "${GITHUB_ENV}"
fi
