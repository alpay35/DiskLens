import SwiftUI

/// Available visualization modes in DiskLens.
enum VisualizationMode: String, CaseIterable, Identifiable {
    case sunburst
    case treemap
    case barList

    var id: String { rawValue }

    var title: String {
        switch self {
        case .sunburst: return "Pasta"
        case .treemap:  return "Kutu"
        case .barList:  return "Liste"
        }
    }

    var systemImage: String {
        switch self {
        case .sunburst: return "chart.pie.fill"
        case .treemap:  return "square.grid.2x2.fill"
        case .barList:  return "list.bullet.below.rectangle"
        }
    }

    var shortcutKey: KeyEquivalent {
        switch self {
        case .sunburst: return "1"
        case .treemap:  return "2"
        case .barList:  return "3"
        }
    }
}

/// Shared actions supported identically across all visualization modes.
struct DiskVisualizationActions {
    let onDrillDown: (DiskNode) -> Void
    let onStepUp: () -> Void
    let onRevealInFinder: (DiskNode) -> Void
    let onCopyPath: (DiskNode) -> Void
    let onMoveItem: (DiskNode) -> Void
    let onTrashItem: (DiskNode) -> Void
}

/// Common protocol for all disk space visualizations so new views can be plugged in easily.
protocol DiskVisualization: View {
    var rootNode: DiskNode { get }
    var actions: DiskVisualizationActions { get }
}
