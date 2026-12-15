import XCTest
@testable import AgentMeter

@MainActor
final class AgentMeterStoreTests: XCTestCase {
    private var suiteName: String!
    private var defaults: UserDefaults!

    override func setUp() {
        super.setUp()
        suiteName = "AgentMeterStoreTests.\(UUID().uuidString)"
        defaults = UserDefaults(suiteName: suiteName)!
    }

    override func tearDown() {
        defaults.removePersistentDomain(forName: suiteName)
        defaults = nil
        suiteName = nil
        super.tearDown()
    }

    func testDefaultsToAllFourProvidersVisible() {
        let store = AgentMeterStore(defaults: defaults, fetchHandler: Self.stubFetch)

        XCTAssertEqual(store.visibleProviders, Set(AgentProvider.allCases))
        XCTAssertEqual(store.orderedVisibleProviders, [.codex, .claude, .agy, .opencode])
    }

    func testCannotHideLastRemainingProvider() {
        let store = AgentMeterStore(defaults: defaults, fetchHandler: Self.stubFetch)

        store.setVisible(false, for: .claude)
        XCTAssertEqual(store.orderedVisibleProviders, [.codex, .agy, .opencode])
        XCTAssertTrue(store.canHide(.codex))
        XCTAssertTrue(store.canHide(.agy))

        store.setVisible(false, for: .agy)
        store.setVisible(false, for: .opencode)
        XCTAssertEqual(store.orderedVisibleProviders, [.codex])
        XCTAssertFalse(store.canHide(.codex))

        store.setVisible(false, for: .codex)
        XCTAssertEqual(store.orderedVisibleProviders, [.codex])

        store.toggleVisibility(for: .codex)
        XCTAssertEqual(store.orderedVisibleProviders, [.codex])
    }

    func testPersistsAndRestoresVisibilityFromUserDefaults() {
        let store = AgentMeterStore(defaults: defaults, fetchHandler: Self.stubFetch)
        store.setVisible(false, for: .codex)
        store.setVisible(false, for: .agy)

        let restored = AgentMeterStore(defaults: defaults, fetchHandler: Self.stubFetch)
        XCTAssertEqual(restored.orderedVisibleProviders, [.claude, .opencode])
    }

    func testFallsBackToAllProvidersWhenStoredValueIsEmptyOrCorrupt() {
        defaults.set([String](), forKey: AgentMeterStore.visibleProvidersKey)
        let emptyRestored = AgentMeterStore(defaults: defaults, fetchHandler: Self.stubFetch)
        XCTAssertEqual(emptyRestored.visibleProviders, Set(AgentProvider.allCases))

        defaults.set(["unknown", "invalid"], forKey: AgentMeterStore.visibleProvidersKey)
        let corruptRestored = AgentMeterStore(defaults: defaults, fetchHandler: Self.stubFetch)
        XCTAssertEqual(corruptRestored.visibleProviders, Set(AgentProvider.allCases))
    }

    func testRefreshVisibleFetchesOnlyVisibleProviders() async {
        let recorder = FetchRecorder()
        let store = AgentMeterStore(defaults: defaults) { provider in
            recorder.record(provider)
            return try await Self.stubFetch(provider)
        }
        store.setVisible(false, for: .claude)

        await store.refreshVisible()

        XCTAssertEqual(Set(recorder.fetched), [.codex, .agy, .opencode])
        XCTAssertNotNil(store.state(for: .codex).snapshot)
        XCTAssertNotNil(store.state(for: .agy).snapshot)
        XCTAssertNotNil(store.state(for: .opencode).snapshot)
        XCTAssertNil(store.state(for: .claude).snapshot)
    }

    func testRefreshAllFetchesAllProvidersIncludingHidden() async {
        let recorder = FetchRecorder()
        let store = AgentMeterStore(defaults: defaults) { provider in
            recorder.record(provider)
            return try await Self.stubFetch(provider)
        }
        store.setVisible(false, for: .claude)

        await store.refreshAll()

        XCTAssertEqual(Set(recorder.fetched), Set(AgentProvider.allCases))
        for provider in AgentProvider.allCases {
            XCTAssertNotNil(store.state(for: provider).snapshot)
        }
    }

    func testReEnablingHiddenProviderRestoresVisibility() {
        let store = AgentMeterStore(defaults: defaults, fetchHandler: Self.stubFetch)
        store.setVisible(false, for: .claude)
        XCTAssertFalse(store.visibleProviders.contains(.claude))

        store.toggleVisibility(for: .claude)
        XCTAssertTrue(store.visibleProviders.contains(.claude))
        XCTAssertEqual(store.orderedVisibleProviders, [.codex, .claude, .agy, .opencode])
    }

    private static let stubFetch: AgentMeterStore.FetchHandler = { provider in
        switch provider {
        case .codex:
            return .codex(CodexUsageSnapshot(
                primary: .init(id: "primary", usedPercent: 10, windowDurationMinutes: 300, resetsAt: nil),
                secondary: nil,
                planType: "plus"
            ))
        case .claude:
            return .claude(ClaudeUsageSnapshot(
                planType: "pro",
                primaryWindows: [],
                modelWindows: [],
                extraUsage: nil
            ))
        case .agy:
            return .agy(AgyUsageSnapshot(
                description: nil,
                groups: []
            ))
        case .opencode:
            return .opencode(OpenCodeUsageSnapshot(
                planType: "Go",
                windows: []
            ))
        }
    }
}

private final class FetchRecorder: @unchecked Sendable {
    private let lock = NSLock()
    private var items: [AgentProvider] = []

    var fetched: [AgentProvider] {
        lock.lock()
        defer { lock.unlock() }
        return items
    }

    func record(_ provider: AgentProvider) {
        lock.lock()
        items.append(provider)
        lock.unlock()
    }
}
