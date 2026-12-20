import SwiftUI

struct ContentView: View {
    @ObservedObject var viewModel: DiskLensViewModel

    var body: some View {
        ZStack {
            LinearGradient(
                colors: [
                    Color(red: 0.09, green: 0.10, blue: 0.13),
                    Color(red: 0.06, green: 0.07, blue: 0.09)
                ],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            .ignoresSafeArea()

            switch viewModel.state {
            case .home:
                HomeView(
                    volumes: viewModel.volumes,
                    lastScanRoot: viewModel.scanRoot,
                    lastScanDate: viewModel.lastScanDate,
                    errorMessage: viewModel.errorMessage,
                    hoveredCardID: $viewModel.hoveredCardID,
                    excludeCloudStorage: $viewModel.excludeCloudStorage,
                    onResumeLastScan: { viewModel.resumeLastScan() },
                    onClearLastScan: { viewModel.clearLastScan() },
                    onScanURL: { viewModel.startScan(at: $0) },
                    onPickFolder: { viewModel.pickFolderAndScan() },
                    onRefreshVolumes: { viewModel.refreshVolumes() }
                )

            case .scanning(let targetURL):
                ScanningView(
                    targetURL: targetURL,
                    progress: viewModel.scanProgress,
                    onCancel: { viewModel.cancelScan() }
                )

            case .results:
                if let currentRoot = viewModel.currentRoot {
                    explorerView(currentRoot: currentRoot)
                }
            }
        }
        .preferredColorScheme(.dark)
        .frame(minWidth: 960, minHeight: 640)
    }

    @ViewBuilder
    private func explorerView(currentRoot: DiskNode) -> some View {
        VStack(spacing: 0) {
            // Top Navigation & Breadcrumb Bar
            HStack(spacing: 10) {
                Button {
                    viewModel.goHome()
                } label: {
                    Image(systemName: "house")
                        .font(.system(size: 13, weight: .semibold))
                        .frame(width: 28, height: 28)
                        .background(.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 7))
                }
                .buttonStyle(.plain)
                .help("Ana Ekrana Dön")

                Button {
                    viewModel.stepUp()
                } label: {
                    Image(systemName: "chevron.left")
                        .font(.system(size: 13, weight: .semibold))
                        .frame(width: 28, height: 28)
                        .background(.white.opacity(currentRoot.parent != nil ? 0.08 : 0.03), in: RoundedRectangle(cornerRadius: 7))
                }
                .buttonStyle(.plain)
                .disabled(currentRoot.parent == nil)
                .opacity(currentRoot.parent != nil ? 1.0 : 0.4)
                .help("Üst Klasöre Çık")

                // Breadcrumb trail
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 4) {
                        let trail = currentRoot.breadcrumbPath
                        ForEach(Array(trail.enumerated()), id: \.element.id) { idx, node in
                            if idx > 0 {
                                Image(systemName: "chevron.right")
                                    .font(.system(size: 9, weight: .semibold))
                                    .foregroundStyle(.tertiary)
                            }
                            Button {
                                viewModel.setCurrentRoot(node)
                            } label: {
                                Text(node.name)
                                    .font(.system(size: 12.5, weight: idx == trail.count - 1 ? .semibold : .regular))
                                    .foregroundStyle(idx == trail.count - 1 ? .primary : .secondary)
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 4)
                                    .background(
                                        idx == trail.count - 1
                                            ? Color.white.opacity(0.10)
                                            : Color.clear,
                                        in: RoundedRectangle(cornerRadius: 6)
                                    )
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }

                Spacer()

                // Segmented View Mode Switcher (always visible, single click)
                HStack(spacing: 2) {
                    ForEach(VisualizationMode.allCases) { mode in
                        let isSelected = (viewModel.viewMode == mode)
                        Button {
                            viewModel.viewMode = mode
                        } label: {
                            HStack(spacing: 5) {
                                Image(systemName: mode.systemImage)
                                    .font(.system(size: 11.5, weight: .semibold))
                                Text(mode.title)
                                    .font(.system(size: 12, weight: isSelected ? .semibold : .medium))
                            }
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background(
                                isSelected ? Color.accentColor : Color.clear,
                                in: RoundedRectangle(cornerRadius: 6)
                            )
                            .foregroundStyle(isSelected ? .white : .secondary)
                        }
                        .buttonStyle(.plain)
                        .help("\(mode.title) görünümü (⌘\(mode == .sunburst ? "1" : mode == .treemap ? "2" : "3"))")
                    }
                }
                .padding(3)
                .background(.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 8))

                // Toggle right sidebar panel (hidden automatically in BarList mode)
                if viewModel.viewMode != .barList {
                    Button {
                        viewModel.isSidebarVisible.toggle()
                    } label: {
                        Image(systemName: "sidebar.right")
                            .font(.system(size: 13, weight: .semibold))
                            .frame(width: 28, height: 28)
                            .background(
                                viewModel.isSidebarVisible ? Color.accentColor.opacity(0.28) : Color.white.opacity(0.08),
                                in: RoundedRectangle(cornerRadius: 7)
                            )
                            .foregroundStyle(viewModel.isSidebarVisible ? Color.accentColor : .secondary)
                    }
                    .buttonStyle(.plain)
                    .help(viewModel.isSidebarVisible ? "Yan Paneli Gizle (⌘⌥S)" : "Yan Paneli Göster (⌘⌥S)")
                }

                Button {
                    viewModel.revealInFinder(currentRoot)
                } label: {
                    Image(systemName: "folder")
                        .font(.system(size: 12.5, weight: .semibold))
                        .frame(width: 28, height: 28)
                        .background(.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 7))
                }
                .buttonStyle(.plain)
                .help("Finder'da Aç")

                Button {
                    viewModel.rescanCurrent()
                } label: {
                    Image(systemName: "arrow.clockwise")
                        .font(.system(size: 12.5, weight: .semibold))
                        .frame(width: 28, height: 28)
                        .background(.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 7))
                }
                .buttonStyle(.plain)
                .help("Yeniden Tara")

                Button {
                    viewModel.pickFolderAndScan()
                } label: {
                    Label("Klasör Seç", systemImage: "folder.badge.plus")
                        .font(.system(size: 12, weight: .medium))
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(Color.accentColor.opacity(0.85), in: RoundedRectangle(cornerRadius: 7))
                        .foregroundStyle(.white)
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 10)
            .background(.black.opacity(0.28))

            Divider()
                .opacity(0.4)

            // Main Split: Active Visualization + Optional Sidebar List
            let actions = viewModel.visualizationActions
            HStack(spacing: 0) {
                Group {
                    switch viewModel.viewMode {
                    case .sunburst:
                        SunburstView(
                            rootNode: currentRoot,
                            slices: viewModel.slices,
                            hoveredNode: $viewModel.hoveredNode,
                            isHoveringCenter: $viewModel.isHoveringCenter,
                            actions: actions
                        )
                        .padding(24)

                    case .treemap:
                        TreemapView(
                            rootNode: currentRoot,
                            hoveredNode: $viewModel.hoveredNode,
                            actions: actions
                        )
                        .padding(16)

                    case .barList:
                        BarListView(
                            rootNode: currentRoot,
                            hoveredNode: $viewModel.hoveredNode,
                            searchText: $viewModel.searchText,
                            actions: actions
                        )
                    }
                }
                .id(viewModel.revision)
                .frame(maxWidth: .infinity, maxHeight: .infinity)

                if viewModel.viewMode != .barList && viewModel.isSidebarVisible {
                    Divider()
                        .opacity(0.4)

                    SidebarListView(
                        rootNode: currentRoot,
                        hoveredNode: $viewModel.hoveredNode,
                        searchText: $viewModel.searchText,
                        actions: actions
                    )
                    .id(viewModel.revision)
                    .frame(width: 340)
                }
            }

            Divider()
                .opacity(0.4)

            // Bottom Status Bar
            HStack(spacing: 12) {
                let activeNode = viewModel.hoveredNode ?? currentRoot
                Image(systemName: activeNode.isDirectory ? "folder.fill" : "doc.fill")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                Text(activeNode.url.path)
                    .font(.system(size: 11.5, design: .monospaced))
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                    .truncationMode(.middle)

                Spacer()

                if viewModel.scanProgress.skippedItems > 0 {
                    Text("\(viewModel.scanProgress.skippedItems) korumalı öğe atlandı")
                        .font(.caption)
                        .foregroundStyle(.tertiary)
                }

                Text("Toplam: \(DiskNode.formatBytes(currentRoot.size)) • \(currentRoot.itemCount) öğe")
                    .font(.system(size: 11.5, weight: .medium, design: .rounded))
                    .foregroundStyle(.secondary)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 7)
            .background(.black.opacity(0.32))
        }
    }
}

private struct ScanningView: View {
    let targetURL: URL
    let progress: ScanProgress
    let onCancel: () -> Void

    var body: some View {
        VStack(spacing: 22) {
            TimelineView(.animation) { timeline in
                let angle = (timeline.date.timeIntervalSinceReferenceDate * 300.0)
                    .truncatingRemainder(dividingBy: 360.0)

                ZStack {
                    Circle()
                        .stroke(.white.opacity(0.08), lineWidth: 10)
                        .frame(width: 110, height: 110)

                    Circle()
                        .trim(from: 0, to: 0.72)
                        .stroke(
                            AngularGradient(
                                colors: [
                                    Color(hue: 0.56, saturation: 0.85, brightness: 0.95),
                                    Color(hue: 0.76, saturation: 0.80, brightness: 0.95),
                                    Color(hue: 0.95, saturation: 0.85, brightness: 0.95)
                                ],
                                center: .center
                            ),
                            style: StrokeStyle(lineWidth: 10, lineCap: .round)
                        )
                        .frame(width: 110, height: 110)
                        .rotationEffect(.degrees(angle))

                    Image(systemName: "magnifyingglass")
                        .font(.system(size: 28, weight: .medium))
                        .foregroundStyle(.white.opacity(0.9))
                }
            }

            VStack(spacing: 6) {
                Text("Taranıyor: \(targetURL.lastPathComponent.isEmpty ? targetURL.path : targetURL.lastPathComponent)")
                    .font(.title3.weight(.semibold))

                Text(DiskNode.formatBytes(progress.totalBytes))
                    .font(.system(size: 28, weight: .bold, design: .rounded))
                    .foregroundStyle(Color.accentColor)
            }

            HStack(spacing: 24) {
                VStack(spacing: 2) {
                    Text("\(progress.scannedFolders)")
                        .font(.system(size: 16, weight: .semibold, design: .rounded))
                    Text("Klasör")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }

                Divider()
                    .frame(height: 28)

                VStack(spacing: 2) {
                    Text("\(progress.scannedFiles)")
                        .font(.system(size: 16, weight: .semibold, design: .rounded))
                    Text("Dosya")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }
            .padding(.horizontal, 24)
            .padding(.vertical, 12)
            .background(.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 12))

            Text(progress.currentPath)
                .font(.system(size: 11, design: .monospaced))
                .foregroundStyle(.tertiary)
                .lineLimit(1)
                .truncationMode(.middle)
                .frame(maxWidth: 520)

            Button(role: .cancel, action: onCancel) {
                Text("Taramayı İptal Et")
                    .font(.system(size: 13, weight: .medium))
                    .padding(.horizontal, 18)
                    .padding(.vertical, 8)
                    .background(.white.opacity(0.10), in: Capsule())
            }
            .buttonStyle(.plain)
            .padding(.top, 4)
        }
        .padding(40)
    }
}
