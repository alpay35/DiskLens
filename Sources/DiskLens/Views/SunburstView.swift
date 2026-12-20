import AppKit
import SwiftUI

struct SunburstView: DiskVisualization {
    let rootNode: DiskNode
    let slices: [SunburstSlice]
    @Binding var hoveredNode: DiskNode?
    @Binding var isHoveringCenter: Bool
    let actions: DiskVisualizationActions

    private let maxDepth = DiskLensViewModel.maxSunburstDepth

    var body: some View {
        GeometryReader { geo in
            let side = min(geo.size.width, geo.size.height)
            let center = CGPoint(x: geo.size.width / 2, y: geo.size.height / 2)
            let outerRadius = max(60, side * 0.47)
            let innerRadius = outerRadius * 0.30
            let ringThickness = (outerRadius - innerRadius) / CGFloat(maxDepth)

            ZStack {
                // Subtle ambient glow behind the sunburst
                Circle()
                    .fill(
                        RadialGradient(
                            colors: [
                                Color.accentColor.opacity(0.10),
                                Color.clear
                            ],
                            center: .center,
                            startRadius: innerRadius * 0.8,
                            endRadius: outerRadius * 1.12
                        )
                    )
                    .frame(width: outerRadius * 2.24, height: outerRadius * 2.24)
                    .allowsHitTesting(false)

                // Sunburst rings rendered at 60fps via Canvas
                Canvas { context, size in
                    let canvasCenter = CGPoint(x: size.width / 2, y: size.height / 2)
                    let hoveredID = hoveredNode?.id
                    let hoveredSlice = hoveredID.flatMap { id in slices.first(where: { $0.node.id == id }) }

                    // Draw faint concentric guide rings
                    for ring in 1...maxDepth {
                        let r = innerRadius + CGFloat(ring) * ringThickness
                        let guideRect = CGRect(
                            x: canvasCenter.x - r,
                            y: canvasCenter.y - r,
                            width: r * 2,
                            height: r * 2
                        )
                        context.stroke(
                            Path(ellipseIn: guideRect),
                            with: .color(.white.opacity(0.04)),
                            lineWidth: 1
                        )
                    }

                    for slice in slices {
                        let rInner = innerRadius + CGFloat(slice.depth - 1) * ringThickness + 1.2
                        let isExactHover = (slice.node.id == hoveredID)
                        let isAncestorOfHover = hoveredSlice?.ancestorIDs.contains(slice.node.id) ?? false
                        let isDescendantOfHover = hoveredID.map { slice.ancestorIDs.contains($0) } ?? false

                        let expand: CGFloat = isExactHover ? 4.0 : 0.0
                        let rOuter = innerRadius + CGFloat(slice.depth) * ringThickness - 1.2 + expand

                        let startRad = slice.startAngle - .pi / 2
                        let endRad = slice.endAngle - .pi / 2

                        let gap = slice.angularSpan > 0.035 ? 0.004 : 0.0
                        let sAngle = startRad + gap
                        let eAngle = max(sAngle + 0.002, endRad - gap)

                        var path = Path()
                        path.addArc(
                            center: canvasCenter,
                            radius: rOuter,
                            startAngle: .radians(sAngle),
                            endAngle: .radians(eAngle),
                            clockwise: false
                        )
                        path.addArc(
                            center: canvasCenter,
                            radius: rInner,
                            startAngle: .radians(eAngle),
                            endAngle: .radians(sAngle),
                            clockwise: true
                        )
                        path.closeSubpath()

                        let opacity: Double
                        if hoveredID == nil {
                            opacity = 0.92
                        } else if isExactHover {
                            opacity = 1.0
                        } else if isAncestorOfHover || isDescendantOfHover {
                            opacity = 0.85
                        } else {
                            opacity = 0.28
                        }

                        context.fill(path, with: .color(slice.color.opacity(opacity)))

                        if isExactHover {
                            context.stroke(path, with: .color(.white.opacity(0.95)), lineWidth: 1.8)
                        } else if slice.angularSpan > 0.025 {
                            context.stroke(path, with: .color(.black.opacity(0.22)), lineWidth: 0.6)
                        }
                    }
                }
                .contentShape(Rectangle())
                .onContinuousHover { phase in
                    switch phase {
                    case .active(let location):
                        handleHover(
                            at: location,
                            center: center,
                            innerRadius: innerRadius,
                            outerRadius: outerRadius,
                            ringThickness: ringThickness
                        )
                    case .ended:
                        isHoveringCenter = false
                        hoveredNode = nil
                    }
                }
                .onTapGesture(coordinateSpace: .local) { location in
                    handleTap(
                        at: location,
                        center: center,
                        innerRadius: innerRadius,
                        outerRadius: outerRadius,
                        ringThickness: ringThickness
                    )
                }
                .overlay(
                    RightClickCatcher { point, nsView, event in
                        handleRightClick(
                            at: point,
                            nsView: nsView,
                            event: event,
                            center: center,
                            innerRadius: innerRadius,
                            outerRadius: outerRadius,
                            ringThickness: ringThickness
                        )
                    }
                )

                // Center Hub Overlay
                centerHub(diameter: innerRadius * 1.92)
                    .allowsHitTesting(false)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
    }

    @ViewBuilder
    private func centerHub(diameter: CGFloat) -> some View {
        let displayNode = hoveredNode ?? rootNode
        let canGoUp = rootNode.parent != nil
        let percentage: String = {
            guard rootNode.size > 0 else { return "0%" }
            let pct = (Double(displayNode.size) / Double(rootNode.size)) * 100.0
            if pct >= 10 {
                return String(format: "%.0f%%", pct)
            } else if pct >= 0.1 {
                return String(format: "%.1f%%", pct)
            } else {
                return "<0.1%"
            }
        }()

        ZStack {
            Circle()
                .fill(.ultraThinMaterial)
                .overlay(
                    Circle()
                        .strokeBorder(
                            isHoveringCenter && canGoUp
                                ? Color.accentColor.opacity(0.85)
                                : Color.white.opacity(0.14),
                            lineWidth: isHoveringCenter && canGoUp ? 2.2 : 1.0
                        )
                )
                .shadow(color: .black.opacity(0.32), radius: 14, y: 4)

            VStack(spacing: 4) {
                if isHoveringCenter && canGoUp {
                    Image(systemName: "arrow.up.circle.fill")
                        .font(.system(size: 22))
                        .foregroundStyle(Color.accentColor)
                    Text("Üst Klasöre Çık")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundStyle(.primary)
                    if let parentName = rootNode.parent?.name {
                        Text(parentName)
                            .font(.system(size: 11))
                            .foregroundStyle(.secondary)
                            .lineLimit(1)
                            .truncationMode(.middle)
                    }
                } else {
                    Image(systemName: displayNode.isDirectory ? "folder.fill" : "doc.fill")
                        .font(.system(size: 18))
                        .foregroundStyle(displayNode.isDirectory ? Color.accentColor : .secondary)

                    Text(displayNode.name)
                        .font(.system(size: 13, weight: .semibold))
                        .lineLimit(2)
                        .multilineTextAlignment(.center)
                        .truncationMode(.middle)
                        .padding(.horizontal, 12)

                    Text(DiskNode.formatBytes(displayNode.size))
                        .font(.system(size: 17, weight: .bold, design: .rounded))
                        .foregroundStyle(.primary)

                    HStack(spacing: 6) {
                        if hoveredNode != nil {
                            Text(percentage)
                                .font(.system(size: 11, weight: .semibold, design: .rounded))
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(Color.accentColor.opacity(0.22), in: Capsule())
                        }
                        if displayNode.isDirectory {
                            Text("\(displayNode.itemCount) öğe")
                                .font(.system(size: 11))
                                .foregroundStyle(.secondary)
                        }
                    }

                    if hoveredNode == nil && canGoUp {
                        Text("Geri dönmek için tıkla")
                            .font(.system(size: 10))
                            .foregroundStyle(.tertiary)
                            .padding(.top, 2)
                    } else if let hovered = hoveredNode {
                        Text(hovered.isDirectory && !hovered.children.isEmpty ? "Sol tık: Gir • Sağ tık: Menü" : "Sağ tık: İşlem menüsü")
                            .font(.system(size: 9.5))
                            .foregroundStyle(.tertiary)
                            .padding(.top, 2)
                    }
                }
            }
            .padding(10)
        }
        .frame(width: diameter, height: diameter)
        .scaleEffect(isHoveringCenter && canGoUp ? 1.03 : 1.0)
        .animation(.easeOut(duration: 0.14), value: isHoveringCenter)
    }

    private func hitTest(
        point: CGPoint,
        center: CGPoint,
        innerRadius: CGFloat,
        outerRadius: CGFloat,
        ringThickness: CGFloat
    ) -> HitResult {
        let dx = point.x - center.x
        let dy = point.y - center.y
        let radius = hypot(dx, dy)

        if radius < innerRadius {
            return .center
        }
        if radius > outerRadius + 6 {
            return .outside
        }

        let depth = Int((radius - innerRadius) / ringThickness) + 1
        guard depth >= 1 && depth <= maxDepth else { return .outside }

        var angle = atan2(dy, dx) + .pi / 2
        if angle < 0 {
            angle += 2.0 * .pi
        }

        for slice in slices where slice.depth == depth {
            if angle >= slice.startAngle && angle <= slice.endAngle {
                return .slice(slice)
            }
        }
        return .outside
    }

    private enum HitResult {
        case center
        case slice(SunburstSlice)
        case outside
    }

    private func handleHover(
        at location: CGPoint,
        center: CGPoint,
        innerRadius: CGFloat,
        outerRadius: CGFloat,
        ringThickness: CGFloat
    ) {
        switch hitTest(
            point: location,
            center: center,
            innerRadius: innerRadius,
            outerRadius: outerRadius,
            ringThickness: ringThickness
        ) {
        case .center:
            isHoveringCenter = true
            hoveredNode = nil
        case .slice(let slice):
            isHoveringCenter = false
            if hoveredNode?.id != slice.node.id {
                hoveredNode = slice.node
            }
        case .outside:
            isHoveringCenter = false
            hoveredNode = nil
        }
    }

    private func handleTap(
        at location: CGPoint,
        center: CGPoint,
        innerRadius: CGFloat,
        outerRadius: CGFloat,
        ringThickness: CGFloat
    ) {
        switch hitTest(
            point: location,
            center: center,
            innerRadius: innerRadius,
            outerRadius: outerRadius,
            ringThickness: ringThickness
        ) {
        case .center:
            actions.onStepUp()
        case .slice(let slice):
            if slice.node.isDirectory && !slice.node.children.isEmpty {
                actions.onDrillDown(slice.node)
            }
        case .outside:
            break
        }
    }

    private func handleRightClick(
        at location: CGPoint,
        nsView: NSView,
        event: NSEvent,
        center: CGPoint,
        innerRadius: CGFloat,
        outerRadius: CGFloat,
        ringThickness: CGFloat
    ) {
        switch hitTest(
            point: location,
            center: center,
            innerRadius: innerRadius,
            outerRadius: outerRadius,
            ringThickness: ringThickness
        ) {
        case .slice(let slice):
            hoveredNode = slice.node
            NativeNodeMenu.show(for: slice.node, event: event, in: nsView, actions: actions)
        case .center:
            NativeNodeMenu.show(for: rootNode, event: event, in: nsView, actions: actions)
        case .outside:
            break
        }
    }
}
