#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

# Restore the source version even if the compiler or a test fails.
assembly=$(mktemp)
cp src/AssemblyInfo.cs "$assembly"
trap 'cp "$assembly" src/AssemblyInfo.cs; rm -f "$assembly"' EXIT
version=$(python3 fork/version.py --stamp)
bash src/build.sh
bash tests/autostart/run.sh
UASWITCH_TEST_SOURCE="$PWD/tests/custom/UpdaterTests.cs" bash tests/autostart/run.sh
UASWITCH_TEST_SOURCE="$PWD/tests/custom/EarlyLayoutTests.cs" bash tests/autostart/run.sh
UASWITCH_TEST_SOURCE="$PWD/tests/custom/AiRewriteTests.cs" bash tests/autostart/run.sh
bash src/package.sh
(
    cd out
    cp UaSwitch-win.zip "UaSwitch-plus-$version-win.zip"
    printf 'UaSwitch+ %s\nOriginal UaSwitch base: %s\nFork releases: https://github.com/Qlexe/UaSwitch/releases\nOriginal author: Ruslan Pichkar (MIT). Third-party notices included.\nClose UaSwitch and keep your previous executable before replacing it.\n' "$version" "${version%.*}" > FORK-README.txt
    zip -q -X "UaSwitch-plus-$version-win.zip" FORK-README.txt
    sha256sum "UaSwitch-plus-$version-win.zip" UaSwitch.exe > "SHA256SUMS-$version.txt"
)
echo "Built UaSwitch+ $version"
