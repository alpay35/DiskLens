import SwiftUI

struct HomeView: View {
    let volumes: [VolumeInfo]
    let errorMessage: String?
    @Binding var hoveredCardID: String?
    @Binding var excludeCloudStorage: Bool
    let onScanURL: (URL) -> Void
    let onPickFolder: () -> Void
    let onRefreshVolumes: () -> Void

    var body: some View {
        ScrollView {
            VStack(spacing: 28) {
                // App Hero Header
                VStack(spacing: 10) {
                    ZStack {
                        Circle()
                            .fill(
                                AngularGradient(
                                    colors: [
                                        Color(hue: 0.56, saturation: 0.8, brightness: 0.95),
                                        Color(hue: 0.74, saturation: 0.78, brightness: 0.92),
                                        Color(hue: 0.95, saturation: 0.8, brightness: 0.95),
                                        Color(hue: 0.09, saturation: 0.85, brightness: 0.95),
                                        Color(hue: 0.42, saturation: 0.78, brightness: 0.88),
                                        Color(hue: 0.56, saturation: 0.8, brightness: 0.95)
                                    ],
                                    center: .center
                                )
                            )
                            .frame(width: 72, height: 72)
                            .mask(
                                Circle()
                                    .stroke(lineWidth: 16)
                                    .frame(width: 54, height: 54)
                            )

                        Image(systemName: "internaldrive.fill")
                            .font(.system(size: 22))
                            .foregroundStyle(.white)
                    }

                    Text("DiskLens")
                        .font(.system(size: 28, weight: .bold, design: .rounded))

                    Text("Diskinizi tarayın, katmanlı pasta grafikle derine inerek hangi klasörün ne kadar yer kapladığını anında görün.")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                        .multilineTextAlignment(.center)
                        .frame(maxWidth: 460)
                }
                .padding(.top, 12)

                if let errorMessage {
                    HStack(spacing: 8) {
                        Image(systemName: "exclamationmark.triangle.fill")
                            .foregroundStyle(.orange)
                        Text(errorMessage)
                            .font(.callout)
                    }
                    .padding(12)
                    .background(.orange.opacity(0.14), in: RoundedRectangle(cornerRadius: 10))
                }

                // Quick Actions
                VStack(alignment: .leading, spacing: 12) {
                    Text("Hızlı Başlangıç")
                        .font(.headline)
                        .foregroundStyle(.secondary)

                    HStack(spacing: 14) {
                        QuickActionCard(
                            icon: "house.fill",
                            tint: Color(hue: 0.56, saturation: 0.8, brightness: 0.95),
                            title: "Kullanıcı Klasörüm",
                            subtitle: FileManager.default.homeDirectoryForCurrentUser.path,
                            buttonTitle: "Tara",
                            isHovered: hoveredCardID == "quick-home"
                        ) {
                            onScanURL(FileManager.default.homeDirectoryForCurrentUser)
                        }
                        .onHover { hovering in
                            hoveredCardID = hovering ? "quick-home" : (hoveredCardID == "quick-home" ? nil : hoveredCardID)
                        }

                        QuickActionCard(
                            icon: "folder.badge.plus",
                            tint: Color(hue: 0.42, saturation: 0.78, brightness: 0.88),
                            title: "Özel Klasör Seç",
                            subtitle: "İstediğiniz herhangi bir klasörü analiz edin",
                            buttonTitle: "Seç...",
                            isHovered: hoveredCardID == "quick-pick"
                        ) {
                            onPickFolder()
                        }
                        .onHover { hovering in
                            hoveredCardID = hovering ? "quick-pick" : (hoveredCardID == "quick-pick" ? nil : hoveredCardID)
                        }
                    }
                }

                // Mounted Disks
                VStack(alignment: .leading, spacing: 12) {
                    HStack {
                        Text("Bağlı Diskler")
                            .font(.headline)
                            .foregroundStyle(.secondary)
                        Spacer()
                        Button {
                            onRefreshVolumes()
                        } label: {
                            Label("Yenile", systemImage: "arrow.clockwise")
                                .font(.caption)
                        }
                        .buttonStyle(.borderless)
                    }

                    VStack(spacing: 10) {
                        ForEach(volumes) { volume in
                            let cardKey = "vol-\(volume.url.path)"
                            VolumeCard(
                                volume: volume,
                                isHovered: hoveredCardID == cardKey
                            ) {
                                onScanURL(volume.url)
                            }
                            .onHover { hovering in
                                hoveredCardID = hovering ? cardKey : (hoveredCardID == cardKey ? nil : hoveredCardID)
                            }
                        }
                    }
                }

                // Cloud storage exclusion toggle
                HStack(spacing: 12) {
                    Image(systemName: "icloud.slash")
                        .font(.system(size: 16))
                        .foregroundStyle(Color.accentColor)
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Bulut klasörlerini hariç tut (Önerilen)")
                            .font(.system(size: 13, weight: .semibold))
                        Text("iCloud Drive, Google Drive, OneDrive ve Dropbox (CloudStorage) sanal klasörleri taranmaz; yalnızca yerel disk boyutları hesaplanır.")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                    Spacer()
                    Toggle("", isOn: $excludeCloudStorage)
                        .labelsHidden()
                        .toggleStyle(.switch)
                }
                .padding(14)
                .background(.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 12))

                // Helpful permission tip
                HStack(spacing: 10) {
                    Image(systemName: "info.circle")
                        .foregroundStyle(.secondary)
                    Text("İpucu: Tüm diski (/) tararken bazı sistem klasörlerine erişmek için Sistem Ayarları → Gizlilik ve Güvenlik → Tam Disk Erişimi izni gerekebilir.")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
                .padding(12)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 10))
            }
            .padding(32)
            .frame(maxWidth: 740)
            .frame(maxWidth: .infinity)
        }
    }
}

private struct QuickActionCard: View {
    let icon: String
    let tint: Color
    let title: String
    let subtitle: String
    let buttonTitle: String
    let isHovered: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 14) {
                ZStack {
                    RoundedRectangle(cornerRadius: 12)
                        .fill(tint.opacity(0.18))
                        .frame(width: 44, height: 44)
                    Image(systemName: icon)
                        .font(.system(size: 19))
                        .foregroundStyle(tint)
                }

                VStack(alignment: .leading, spacing: 3) {
                    Text(title)
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(.primary)
                    Text(subtitle)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                }

                Spacer()

                Text(buttonTitle)
                    .font(.system(size: 12, weight: .semibold))
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(tint.opacity(0.22), in: Capsule())
                    .foregroundStyle(tint)
            }
            .padding(14)
            .background(
                RoundedRectangle(cornerRadius: 14)
                    .fill(.white.opacity(isHovered ? 0.09 : 0.05))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14)
                            .strokeBorder(.white.opacity(isHovered ? 0.18 : 0.08), lineWidth: 1)
                    )
            )
        }
        .buttonStyle(.plain)
    }
}

private struct VolumeCard: View {
    let volume: VolumeInfo
    let isHovered: Bool
    let onScan: () -> Void

    var body: some View {
        HStack(spacing: 16) {
            ZStack {
                RoundedRectangle(cornerRadius: 12)
                    .fill(Color.accentColor.opacity(0.16))
                    .frame(width: 46, height: 46)
                Image(systemName: volume.url.path == "/" ? "internaldrive.fill" : "externaldrive.fill")
                    .font(.system(size: 20))
                    .foregroundStyle(Color.accentColor)
            }

            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Text(volume.name)
                        .font(.system(size: 15, weight: .semibold))
                    Spacer()
                    Text("\(DiskNode.formatBytes(volume.usedCapacity)) dolu / \(DiskNode.formatBytes(volume.totalCapacity))")
                        .font(.system(size: 12, design: .rounded))
                        .foregroundStyle(.secondary)
                }

                GeometryReader { geo in
                    ZStack(alignment: .leading) {
                        Capsule()
                            .fill(.white.opacity(0.08))
                        Capsule()
                            .fill(
                                LinearGradient(
                                    colors: [
                                        Color(hue: 0.56, saturation: 0.80, brightness: 0.95),
                                        volume.usedFraction > 0.85
                                            ? Color(hue: 0.98, saturation: 0.85, brightness: 0.95)
                                            : Color(hue: 0.74, saturation: 0.75, brightness: 0.92)
                                    ],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .frame(width: max(6, geo.size.width * volume.usedFraction))
                    }
                }
                .frame(height: 8)

                HStack {
                    Text(volume.url.path)
                        .font(.caption2)
                        .foregroundStyle(.tertiary)
                    Spacer()
                    Text("\(DiskNode.formatBytes(volume.availableCapacity)) boş")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }

            Button(action: onScan) {
                Text("Tara")
                    .font(.system(size: 13, weight: .semibold))
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .background(Color.accentColor, in: Capsule())
                    .foregroundStyle(.white)
            }
            .buttonStyle(.plain)
        }
        .padding(16)
        .background(
            RoundedRectangle(cornerRadius: 14)
                .fill(.white.opacity(isHovered ? 0.08 : 0.05))
                .overlay(
                    RoundedRectangle(cornerRadius: 14)
                        .strokeBorder(.white.opacity(isHovered ? 0.16 : 0.08), lineWidth: 1)
                )
        )
    }
}
