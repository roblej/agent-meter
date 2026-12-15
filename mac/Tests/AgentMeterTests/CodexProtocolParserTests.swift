import XCTest
@testable import AgentMeter

final class CodexProtocolParserTests: XCTestCase {
    func testBuildsSnapshotFromCodexBucket() throws {
        let rateLimits: [String: Any] = [
            "rateLimits": ["primary": ["usedPercent": 99]],
            "rateLimitsByLimitId": [
                "codex": [
                    "primary": [
                        "usedPercent": 6,
                        "windowDurationMins": 10_080,
                        "resetsAt": 1_784_780_875
                    ],
                    "planType": "plus"
                ]
            ]
        ]

        let snapshot = try CodexProtocolParser.makeSnapshot(rateLimitsResult: rateLimits)

        XCTAssertEqual(snapshot.usedPercent, 6)
        XCTAssertEqual(snapshot.remainingPercent, 94)
        XCTAssertEqual(snapshot.windowLabel, "7일 한도")
        XCTAssertEqual(snapshot.planType, "plus")
    }

    func testRejectsMissingPrimaryWindow() {
        XCTAssertThrowsError(
            try CodexProtocolParser.makeSnapshot(rateLimitsResult: ["rateLimits": [:]])
        )
    }

    func testParsesPrimaryAndSecondaryWindowsInDurationOrder() throws {
        let rateLimits: [String: Any] = [
            "rateLimits": [
                "primary": [
                    "usedPercent": 14,
                    "windowDurationMins": 300,
                    "resetsAt": 1_797_237_044
                ],
                "secondary": [
                    "usedPercent": 97,
                    "windowDurationMins": 10_080,
                    "resetsAt": 1_797_653_097
                ],
                "planType": "plus"
            ]
        ]

        let snapshot = try CodexProtocolParser.makeSnapshot(rateLimitsResult: rateLimits)

        XCTAssertEqual(snapshot.orderedWindows.map(\.label), ["5시간 한도", "7일 한도"])
        XCTAssertEqual(snapshot.orderedWindows.map(\.remainingPercent), [86, 3])
        XCTAssertEqual(snapshot.headlineRemainingPercent, 3)
        XCTAssertEqual(snapshot.stackedReadout?.map(\.label), ["5h", "7d"])
        XCTAssertEqual(snapshot.stackedReadout?.map(\.remainingPercent), [86, 3])
    }

    func testSortsReversedPrimaryAndSecondaryWindowsByDuration() throws {
        let rateLimits: [String: Any] = [
            "rateLimits": [
                "primary": [
                    "usedPercent": 97,
                    "windowDurationMins": 10_080
                ],
                "secondary": [
                    "usedPercent": 14,
                    "windowDurationMins": 300
                ]
            ]
        ]

        let snapshot = try CodexProtocolParser.makeSnapshot(rateLimitsResult: rateLimits)

        XCTAssertEqual(snapshot.orderedWindows.map(\.label), ["5시간 한도", "7일 한도"])
        XCTAssertEqual(snapshot.stackedReadout?.map(\.label), ["5h", "7d"])
        XCTAssertEqual(snapshot.stackedReadout?.map(\.remainingPercent), [86, 3])
    }
}
