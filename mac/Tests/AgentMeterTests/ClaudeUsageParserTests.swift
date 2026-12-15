import XCTest
@testable import AgentMeter

final class ClaudeUsageParserTests: XCTestCase {
    func testParsesOAuthUsageResponse() throws {
        let json = """
        {
          "five_hour": {
            "utilization": 33.0,
            "resets_at": "2026-04-11T07:00:00.528743+00:00"
          },
          "seven_day": {
            "utilization": 13.0,
            "resets_at": "2026-04-17T00:59:59.951713+00:00"
          },
          "seven_day_opus": null,
          "seven_day_sonnet": {
            "utilization": 1.0,
            "resets_at": "2026-04-16T03:00:00.951719+00:00"
          },
          "extra_usage": {
            "is_enabled": false,
            "monthly_limit": null,
            "used_credits": null,
            "utilization": null
          }
        }
        """

        let snapshot = try ClaudeUsageParser.parseUsage(data: Data(json.utf8), planType: "max")

        XCTAssertEqual(snapshot.planType, "max")
        XCTAssertEqual(snapshot.primaryWindows.count, 2)
        XCTAssertEqual(snapshot.modelWindows.count, 1)
        XCTAssertEqual(snapshot.headlineRemainingPercent, 67)
        XCTAssertEqual(snapshot.headlineUsedPercent, 33)
        XCTAssertEqual(snapshot.fiveHourRemainingPercent, 67)
        XCTAssertEqual(snapshot.weeklyRemainingPercent, 87)
        XCTAssertEqual(snapshot.stackedReadout?.map(\.label), ["5h", "7d"])
        XCTAssertEqual(snapshot.stackedReadout?.map(\.remainingPercent), [67, 87])

        XCTAssertEqual(snapshot.primaryWindows[0].label, "5시간 한도")
        XCTAssertEqual(snapshot.primaryWindows[0].remainingPercent, 67)
        XCTAssertNotNil(snapshot.primaryWindows[0].resetsAt)

        XCTAssertEqual(snapshot.primaryWindows[1].label, "주간 한도")
        XCTAssertEqual(snapshot.primaryWindows[1].remainingPercent, 87)

        XCTAssertEqual(snapshot.modelWindows[0].label, "Sonnet 주간")
        XCTAssertEqual(snapshot.modelWindows[0].remainingPercent, 99)
        XCTAssertEqual(snapshot.extraUsage?.isEnabled, false)
    }

    func testParsesCredentialsJSON() {
        let json = """
        {
          "claudeAiOauth": {
            "accessToken": "sk-ant-oat01-example-token",
            "subscriptionType": "pro"
          }
        }
        """

        let credentials = ClaudeUsageParser.parseCredentials(data: Data(json.utf8))
        XCTAssertEqual(credentials?.accessToken, "sk-ant-oat01-example-token")
        XCTAssertEqual(credentials?.subscriptionType, "pro")
    }

    func testRejectsEmptyUsagePayload() {
        let json = "{}"
        XCTAssertThrowsError(try ClaudeUsageParser.parseUsage(data: Data(json.utf8))) { error in
            XCTAssertEqual(error as? ClaudeUsageError, .invalidResponse)
        }
    }

    func testStackedReadoutIsNilWhenOnlyOnePrimaryWindowPresent() throws {
        let json = """
        {
          "five_hour": {
            "utilization": 25.0
          }
        }
        """

        let snapshot = try ClaudeUsageParser.parseUsage(data: Data(json.utf8))
        XCTAssertEqual(snapshot.fiveHourRemainingPercent, 75)
        XCTAssertNil(snapshot.weeklyRemainingPercent)
        XCTAssertNil(snapshot.stackedReadout)
    }
}
