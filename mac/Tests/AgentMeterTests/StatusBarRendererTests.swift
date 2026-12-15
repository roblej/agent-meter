import AppKit
import XCTest
@testable import AgentMeter

@MainActor
final class StatusBarRendererTests: XCTestCase {
    func testCombinedStatusImageScalesWidthWithProviderCount() {
        let states = makeSampleStates()

        let one = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.codex],
            states: states
        )
        let two = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.codex, .claude],
            states: states
        )
        let three = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.codex, .claude, .agy],
            states: states
        )

        for image in [one, two, three] {
            XCTAssertTrue(image.isTemplate)
            XCTAssertEqual(image.size.height, 22.0)
            XCTAssertGreaterThan(image.size.width, 0)
            XCTAssertNotNil(image.tiffRepresentation)
        }

        XCTAssertLessThan(one.size.width, two.size.width)
        XCTAssertLessThan(two.size.width, three.size.width)
        XCTAssertEqual(
            three.accessibilityDescription,
            "Codex 94%, Claude 80%, Agy 5h 74% 7d 13%"
        )
    }

    func testCombinedStatusImageHandlesLoadingErrorAndEmptyStates() {
        let states: [AgentProvider: ProviderState] = [
            .codex: ProviderState(snapshot: nil, isLoading: true, errorMessage: nil, lastUpdated: nil),
            .claude: ProviderState(snapshot: nil, isLoading: false, errorMessage: "network error", lastUpdated: nil),
            .agy: ProviderState(snapshot: nil, isLoading: false, errorMessage: nil, lastUpdated: nil),
        ]

        let image = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.codex, .claude, .agy],
            states: states
        )

        XCTAssertTrue(image.isTemplate)
        XCTAssertEqual(image.size.height, 22.0)
        XCTAssertGreaterThan(image.size.width, 0)
        XCTAssertNotNil(image.tiffRepresentation)
        XCTAssertEqual(
            image.accessibilityDescription,
            "Codex 불러오는 중, Claude 오류, Agy"
        )
    }

    func testCombinedStatusImageRendersStackedCodexWhenBothWindowsPresent() {
        let singleCodex = CodexUsageSnapshot(
            primary: .init(id: "primary", usedPercent: 14, windowDurationMinutes: 300, resetsAt: nil),
            secondary: nil,
            planType: "plus"
        )
        let stackedCodex = CodexUsageSnapshot(
            primary: .init(id: "primary", usedPercent: 14, windowDurationMinutes: 300, resetsAt: nil),
            secondary: .init(id: "secondary", usedPercent: 97, windowDurationMinutes: 10_080, resetsAt: nil),
            planType: "plus"
        )

        let singleImage = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.codex],
            states: [.codex: ProviderState(snapshot: .codex(singleCodex), isLoading: false, errorMessage: nil, lastUpdated: Date())]
        )
        let stackedImage = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.codex],
            states: [.codex: ProviderState(snapshot: .codex(stackedCodex), isLoading: false, errorMessage: nil, lastUpdated: Date())]
        )

        XCTAssertTrue(stackedImage.isTemplate)
        XCTAssertEqual(stackedImage.size.height, 22.0)
        XCTAssertEqual(stackedImage.accessibilityDescription, "Codex 5h 86% 7d 3%")
        XCTAssertGreaterThan(stackedImage.size.width, singleImage.size.width)
    }

    func testCombinedStatusImageRendersStackedClaudeWhenBothWindowsPresent() {
        let singleClaude = ClaudeUsageSnapshot(
            planType: "max",
            primaryWindows: [
                .init(id: "five_hour", label: "5시간 한도", utilization: 33, resetsAt: nil),
            ],
            modelWindows: [],
            extraUsage: nil
        )
        let stackedClaude = ClaudeUsageSnapshot(
            planType: "max",
            primaryWindows: [
                .init(id: "five_hour", label: "5시간 한도", utilization: 33, resetsAt: nil),
                .init(id: "seven_day", label: "주간 한도", utilization: 13, resetsAt: nil),
            ],
            modelWindows: [],
            extraUsage: nil
        )

        let singleImage = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.claude],
            states: [.claude: ProviderState(snapshot: .claude(singleClaude), isLoading: false, errorMessage: nil, lastUpdated: Date())]
        )
        let stackedImage = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.claude],
            states: [.claude: ProviderState(snapshot: .claude(stackedClaude), isLoading: false, errorMessage: nil, lastUpdated: Date())]
        )

        XCTAssertTrue(stackedImage.isTemplate)
        XCTAssertEqual(stackedImage.size.height, 22.0)
        XCTAssertEqual(stackedImage.accessibilityDescription, "Claude 5h 67% 7d 87%")
        XCTAssertGreaterThan(stackedImage.size.width, singleImage.size.width)
    }

    func testCombinedStatusImageRendersStackedOpenCodeWhenBothWindowsPresent() {
        let singleOpenCode = OpenCodeUsageSnapshot(
            planType: "Go",
            windows: [
                .init(id: "rolling", label: "5시간 한도", usedPercent: 25, status: "ok", resetsAt: nil),
            ]
        )
        let stackedOpenCode = OpenCodeUsageSnapshot(
            planType: "Go",
            windows: [
                .init(id: "rolling", label: "5시간 한도", usedPercent: 33, status: "ok", resetsAt: nil),
                .init(id: "weekly", label: "주간 한도", usedPercent: 13, status: "ok", resetsAt: nil),
            ]
        )

        let singleImage = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.opencode],
            states: [.opencode: ProviderState(snapshot: .opencode(singleOpenCode), isLoading: false, errorMessage: nil, lastUpdated: Date())]
        )
        let stackedImage = StatusBarRenderer.makeCombinedStatusImage(
            providers: [.opencode],
            states: [.opencode: ProviderState(snapshot: .opencode(stackedOpenCode), isLoading: false, errorMessage: nil, lastUpdated: Date())]
        )

        XCTAssertTrue(singleImage.isTemplate)
        XCTAssertEqual(singleImage.size.height, 22.0)
        XCTAssertEqual(singleImage.accessibilityDescription, "OpenCode 75%")
        XCTAssertTrue(stackedImage.isTemplate)
        XCTAssertEqual(stackedImage.size.height, 22.0)
        XCTAssertEqual(stackedImage.accessibilityDescription, "OpenCode 5h 67% 7d 87%")
        XCTAssertGreaterThan(stackedImage.size.width, singleImage.size.width)
    }

    private func makeSampleStates() -> [AgentProvider: ProviderState] {
        let codex = CodexUsageSnapshot(
            primary: .init(id: "primary", usedPercent: 6, windowDurationMinutes: 300, resetsAt: nil),
            secondary: nil,
            planType: "plus"
        )
        let claude = ClaudeUsageSnapshot(
            planType: "max",
            primaryWindows: [
                .init(id: "5h", label: "5시간 한도", utilization: 20, resetsAt: nil),
            ],
            modelWindows: [],
            extraUsage: nil
        )
        let agy = AgyUsageSnapshot(
            description: nil,
            groups: [
                .init(
                    id: "gemini",
                    name: "Gemini",
                    description: nil,
                    buckets: [
                        .init(id: "gemini-5h", name: "5h", description: nil, window: "5h", remainingFraction: 0.74, resetsAt: nil),
                        .init(id: "gemini-weekly", name: "weekly", description: nil, window: "weekly", remainingFraction: 0.13, resetsAt: nil),
                    ]
                ),
            ]
        )

        let opencode = OpenCodeUsageSnapshot(
            planType: "Go",
            windows: [
                .init(id: "rolling", label: "5시간 한도", usedPercent: 26, status: "ok", resetsAt: nil),
                .init(id: "weekly", label: "주간 한도", usedPercent: 70, status: "ok", resetsAt: nil),
            ]
        )

        return [
            .codex: ProviderState(snapshot: .codex(codex), isLoading: false, errorMessage: nil, lastUpdated: Date()),
            .claude: ProviderState(snapshot: .claude(claude), isLoading: false, errorMessage: nil, lastUpdated: Date()),
            .agy: ProviderState(snapshot: .agy(agy), isLoading: false, errorMessage: nil, lastUpdated: Date()),
            .opencode: ProviderState(snapshot: .opencode(opencode), isLoading: false, errorMessage: nil, lastUpdated: Date()),
        ]
    }
}
