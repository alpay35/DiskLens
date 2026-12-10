import SwiftUI

/// Harmonious DaisyDisk-inspired color palette for Sunburst slices and sidebar indicators.
enum SunburstPalette {
    /// Base hues (0...1) chosen for high contrast and aesthetic appeal on dark backgrounds.
    private static let baseHues: [Double] = [
        0.56, // Electric Blue / Cyan
        0.95, // Coral Rose
        0.09, // Warm Amber / Orange
        0.42, // Emerald Mint
        0.74, // Vivid Violet
        0.14, // Golden Yellow
        0.50, // Teal
        0.84, // Magenta Orchid
        0.63, // Cobalt Indigo
        0.30  // Lime Leaf
    ]

    static func topLevelHue(for index: Int) -> Double {
        let base = baseHues[index % baseHues.count]
        let cycle = index / baseHues.count
        let offset = Double(cycle) * 0.037
        return (base + offset).truncatingRemainder(dividingBy: 1.0)
    }

    static func color(hue: Double, depth: Int, siblingIndex: Int, isDirectory: Bool) -> Color {
        let hueShift = (Double(siblingIndex % 5) - 2.0) * 0.012
        let finalHue = (hue + hueShift + 1.0).truncatingRemainder(dividingBy: 1.0)

        let depthFactor = Double(max(0, depth - 1))
        let baseSaturation = isDirectory ? 0.78 : 0.52
        let saturation = max(0.32, baseSaturation - depthFactor * 0.07)

        let baseBrightness = isDirectory ? 0.90 : 0.80
        let brightness = max(0.48, baseBrightness - depthFactor * 0.065)

        return Color(hue: finalHue, saturation: saturation, brightness: brightness)
    }

    static func topLevelColor(for index: Int, isDirectory: Bool) -> Color {
        let hue = topLevelHue(for: index)
        return color(hue: hue, depth: 1, siblingIndex: 0, isDirectory: isDirectory)
    }
}
