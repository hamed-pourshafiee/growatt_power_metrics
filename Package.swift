// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "PowerMeter",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "PowerMeterCore"),
        .executableTarget(name: "PowerMeter", dependencies: ["PowerMeterCore"]),
        .testTarget(
            name: "PowerMeterCoreTests",
            dependencies: ["PowerMeterCore"],
            resources: [.copy("Fixtures")]
        ),
    ]
)
