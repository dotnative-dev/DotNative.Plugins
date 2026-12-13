#!/bin/sh
# Compiles the production macOS PDFKit plugin, its generated contract and the real Swift plugin
# SDK against a C stand-in for the core's transport and runs the harness (a window appears
# briefly). DOTNATIVE_ROOT: a DotNative checkout.
set -eu
ROOT=$(CDPATH= cd -- "$(dirname "$0")/../../.." && pwd)
DOTNATIVE_ROOT=${DOTNATIVE_ROOT:-$ROOT/../dotNative}
OUT=$(mktemp -d)
cc -c "$ROOT/tests/native/mac/TransportStub.c" -o "$OUT/TransportStub.o"
swiftc -swift-version 5 -parse-as-library "$ROOT/tests/native/mac/Harness.swift" "$ROOT/Platform/Mac/DotNative.PdfView.Contracts.g.swift" "$ROOT/Platform/Mac/PdfViewPlugin.swift" "$DOTNATIVE_ROOT"/native/plugins/apple/*.swift "$OUT/TransportStub.o" -o "$OUT/PdfSmoke"
"$OUT/PdfSmoke"
