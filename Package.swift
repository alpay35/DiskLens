// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "DiskLens",
    platforms: [
        .macOS(.v14)
    ],
    products: [
        .executable(name: "DiskLens", targets: ["DiskLens"])
    ],
    targets: [
        .executableTarget(
            name: "DiskLens",
            path: "Sources/DiskLens"
        )
    ]
)
