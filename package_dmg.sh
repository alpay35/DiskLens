#!/bin/bash
set -euo pipefail

PROJECT_DIR="$(cd "$(dirname "$0")" && pwd)"
APP_NAME="DiskLens"
VERSION="${1:-1.0.0}"
DIST_DIR="${PROJECT_DIR}/dist"
APP_BUNDLE="${PROJECT_DIR}/${APP_NAME}.app"

cd "${PROJECT_DIR}"

echo "🔨 Attempting Universal (arm64 + x86_64) release build..."
if swift build -c release --arch arm64 --arch x86_64; then
    BIN_PATH="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)/${APP_NAME}"
    ARCH_LABEL="universal"
    echo "✅ Universal binary built!"
else
    echo "⚠️ Universal build unavailable, falling back to native $(uname -m) release build..."
    swift build -c release
    BIN_PATH="$(swift build -c release --show-bin-path)/${APP_NAME}"
    ARCH_LABEL="$(uname -m)"
fi

if [[ ! -f "${BIN_PATH}" ]]; then
    echo "❌ Binary not found at ${BIN_PATH}"
    exit 1
fi

echo "📦 Assembling ${APP_NAME}.app..."
CONTENTS_DIR="${APP_BUNDLE}/Contents"
MACOS_DIR="${CONTENTS_DIR}/MacOS"
RESOURCES_DIR="${CONTENTS_DIR}/Resources"

rm -rf "${APP_BUNDLE}"
mkdir -p "${MACOS_DIR}" "${RESOURCES_DIR}"
cp "${BIN_PATH}" "${MACOS_DIR}/${APP_NAME}"
chmod +x "${MACOS_DIR}/${APP_NAME}"

# Reuse icon generation via build_app.sh logic
ICONSET_DIR="$(mktemp -d)/AppIcon.iconset"
mkdir -p "${ICONSET_DIR}"

swift - "${ICONSET_DIR}" <<'EOF'
import AppKit
import CoreGraphics

let outDir = CommandLine.arguments[1]
let sizes: [(String, Int)] = [
    ("icon_16x16.png", 16),
    ("icon_16x16@2x.png", 32),
    ("icon_32x32.png", 32),
    ("icon_32x32@2x.png", 64),
    ("icon_128x128.png", 128),
    ("icon_128x128@2x.png", 256),
    ("icon_256x256.png", 256),
    ("icon_256x256@2x.png", 512),
    ("icon_512x512.png", 512),
    ("icon_512x512@2x.png", 1024)
]

func renderIcon(size: Int) -> Data? {
    let s = CGFloat(size)
    let colorSpace = CGColorSpaceCreateDeviceRGB()
    guard let ctx = CGContext(
        data: nil,
        width: size,
        height: size,
        bitsPerComponent: 8,
        bytesPerRow: 0,
        space: colorSpace,
        bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
    ) else { return nil }

    let inset = s * 0.06
    let rect = CGRect(x: inset, y: inset, width: s - inset * 2, height: s - inset * 2)
    let corner = s * 0.22
    let bgPath = CGPath(roundedRect: rect, cornerWidth: corner, cornerHeight: corner, transform: nil)
    ctx.saveGState()
    ctx.addPath(bgPath)
    ctx.clip()

    let bgColors = [
        CGColor(red: 0.13, green: 0.15, blue: 0.22, alpha: 1.0),
        CGColor(red: 0.06, green: 0.07, blue: 0.11, alpha: 1.0)
    ] as CFArray
    if let grad = CGGradient(colorsSpace: colorSpace, colors: bgColors, locations: [0.0, 1.0]) {
        ctx.drawLinearGradient(grad, start: CGPoint(x: 0, y: s), end: CGPoint(x: s, y: 0), options: [])
    }
    ctx.restoreGState()

    let center = CGPoint(x: s / 2, y: s / 2)
    let segments: [(CGFloat, CGFloat, CGFloat, CGFloat, NSColor)] = [
        (0.0, 0.32, 0.16, 0.36, NSColor(calibratedHue: 0.56, saturation: 0.82, brightness: 0.96, alpha: 1)),
        (0.33, 0.56, 0.16, 0.36, NSColor(calibratedHue: 0.95, saturation: 0.80, brightness: 0.95, alpha: 1)),
        (0.57, 0.77, 0.16, 0.36, NSColor(calibratedHue: 0.09, saturation: 0.85, brightness: 0.96, alpha: 1)),
        (0.78, 0.99, 0.16, 0.36, NSColor(calibratedHue: 0.42, saturation: 0.78, brightness: 0.90, alpha: 1)),
        (0.01, 0.18, 0.27, 0.38, NSColor(calibratedHue: 0.58, saturation: 0.70, brightness: 0.88, alpha: 1)),
        (0.19, 0.31, 0.27, 0.38, NSColor(calibratedHue: 0.53, saturation: 0.65, brightness: 0.82, alpha: 1)),
        (0.34, 0.48, 0.27, 0.38, NSColor(calibratedHue: 0.93, saturation: 0.70, brightness: 0.88, alpha: 1)),
        (0.58, 0.71, 0.27, 0.38, NSColor(calibratedHue: 0.12, saturation: 0.75, brightness: 0.90, alpha: 1)),
        (0.79, 0.94, 0.27, 0.38, NSColor(calibratedHue: 0.45, saturation: 0.68, brightness: 0.84, alpha: 1))
    ]

    for (startFrac, endFrac, rInFrac, rOutFrac, color) in segments {
        let rIn = s * rInFrac
        let rOut = s * rOutFrac
        let startA = startFrac * 2 * .pi
        let endA = endFrac * 2 * .pi
        let path = CGMutablePath()
        path.addArc(center: center, radius: rOut, startAngle: startA, endAngle: endA, clockwise: false)
        path.addArc(center: center, radius: rIn, startAngle: endA, endAngle: startA, clockwise: true)
        path.closeSubpath()
        ctx.addPath(path)
        ctx.setFillColor(color.cgColor)
        ctx.fillPath()
    }

    let hubR = s * 0.145
    let hubRect = CGRect(x: center.x - hubR, y: center.y - hubR, width: hubR * 2, height: hubR * 2)
    ctx.setFillColor(CGColor(red: 0.10, green: 0.11, blue: 0.16, alpha: 1.0))
    ctx.fillEllipse(in: hubRect)
    ctx.setStrokeColor(CGColor(red: 1, green: 1, blue: 1, alpha: 0.25))
    ctx.setLineWidth(max(1, s * 0.012))
    ctx.strokeEllipse(in: hubRect)

    guard let cgImage = ctx.makeImage() else { return nil }
    let rep = NSBitmapImageRep(cgImage: cgImage)
    return rep.representation(using: .png, properties: [:])
}

for (filename, px) in sizes {
    if let data = renderIcon(size: px) {
        let url = URL(fileURLWithPath: outDir).appendingPathComponent(filename)
        try? data.write(to: url)
    }
}
EOF

iconutil -c icns "${ICONSET_DIR}" -o "${RESOURCES_DIR}/AppIcon.icns"
rm -rf "$(dirname "${ICONSET_DIR}")"

cat > "${CONTENTS_DIR}/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>tr</string>
    <key>CFBundleExecutable</key>
    <string>${APP_NAME}</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleIdentifier</key>
    <string>com.alpay35.DiskLens</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>${APP_NAME}</string>
    <key>CFBundleDisplayName</key>
    <string>${APP_NAME}</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>${VERSION}</string>
    <key>CFBundleVersion</key>
    <string>1</string>
    <key>LSMinimumSystemVersion</key>
    <string>14.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSPrincipalClass</key>
    <string>NSApplication</string>
</dict>
</plist>
EOF

echo "🔏 Ad-hoc signing ${APP_NAME}.app..."
codesign --force --deep --sign - "${APP_BUNDLE}"

echo "🔍 Binary architectures:"
lipo -info "${MACOS_DIR}/${APP_NAME}"

mkdir -p "${DIST_DIR}"
rm -rf "${DIST_DIR:?}"/*

DMG_PATH="${DIST_DIR}/${APP_NAME}-${VERSION}-macOS-${ARCH_LABEL}.dmg"
ZIP_PATH="${DIST_DIR}/${APP_NAME}-${VERSION}-macOS-${ARCH_LABEL}.zip"

echo "💿 Creating DMG installer: ${DMG_PATH}"
STAGE_DIR="$(mktemp -d)"
cp -R "${APP_BUNDLE}" "${STAGE_DIR}/"
ln -s /Applications "${STAGE_DIR}/Applications"
hdiutil create \
    -volname "${APP_NAME} ${VERSION}" \
    -srcfolder "${STAGE_DIR}" \
    -ov \
    -format UDZO \
    "${DMG_PATH}"
rm -rf "${STAGE_DIR}"

echo "🗜️ Creating ZIP archive: ${ZIP_PATH}"
ditto -c -k --sequesterRsrc --keepParent "${APP_BUNDLE}" "${ZIP_PATH}"

echo "🔐 Generating SHA256 checksums..."
(cd "${DIST_DIR}" && shasum -a 256 "$(basename "${DMG_PATH}")" "$(basename "${ZIP_PATH}")" > SHA256SUMS.txt)

echo "✅ Distribution artifacts ready in ${DIST_DIR}:"
ls -lh "${DIST_DIR}"
