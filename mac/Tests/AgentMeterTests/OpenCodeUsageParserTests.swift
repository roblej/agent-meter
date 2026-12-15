import XCTest
@testable import AgentMeter

final class OpenCodeUsageParserTests: XCTestCase {
    func testParsesAllThreeWindows() throws {
        let json = """
        {
          "usage": {
            "rolling": { "status": "ok", "percent": 15, "resetsAt": "2026-12-15T21:10:33.000Z" },
            "weekly": { "status": "ok", "percent": 35, "resetsAt": "2026-12-21T00:00:00.000Z" },
            "monthly": { "status": "ok", "percent": 55, "resetsAt": "2027-01-15T16:06:25.000Z" }
          }
        }
        """

        let snapshot = try OpenCodeUsageParser.parseUsage(data: Data(json.utf8))

        XCTAssertEqual(snapshot.planType, "Go")
        XCTAssertEqual(snapshot.windows.count, 3)
        XCTAssertEqual(snapshot.windows.map(\.id), ["rolling", "weekly", "monthly"])
        XCTAssertEqual(snapshot.windows.map(\.label), ["5시간 한도", "주간 한도", "월간 한도"])
        XCTAssertEqual(snapshot.windows.map(\.usedPercent), [15, 35, 55])
        XCTAssertEqual(snapshot.windows.map(\.remainingPercent), [85, 65, 45])
        XCTAssertEqual(snapshot.windows.map(\.status), ["ok", "ok", "ok"])
        XCTAssertNotNil(snapshot.windows[0].resetsAt)
        XCTAssertNotNil(snapshot.windows[1].resetsAt)
        XCTAssertNotNil(snapshot.windows[2].resetsAt)
        XCTAssertEqual(snapshot.rollingRemainingPercent, 85)
        XCTAssertEqual(snapshot.weeklyRemainingPercent, 65)
        XCTAssertEqual(snapshot.monthlyRemainingPercent, 45)
        XCTAssertEqual(snapshot.headlineRemainingPercent, 45)
        XCTAssertEqual(snapshot.headlineUsedPercent, 55)
        XCTAssertEqual(snapshot.mostConstrainedWindow?.id, "monthly")
        XCTAssertEqual(snapshot.stackedReadout?.map(\.label), ["5h", "7d"])
        XCTAssertEqual(snapshot.stackedReadout?.map(\.remainingPercent), [85, 65])
    }

    func testParsesPartialWindows() throws {
        let json = """
        {
          "usage": {
            "rolling": { "status": "ok", "percent": 25 }
          }
        }
        """

        let snapshot = try OpenCodeUsageParser.parseUsage(data: Data(json.utf8))

        XCTAssertEqual(snapshot.windows.count, 1)
        XCTAssertEqual(snapshot.rollingRemainingPercent, 75)
        XCTAssertNil(snapshot.weeklyRemainingPercent)
        XCTAssertNil(snapshot.monthlyRemainingPercent)
        XCTAssertEqual(snapshot.headlineRemainingPercent, 75)
        XCTAssertNil(snapshot.stackedReadout)
    }

    func testParsesUsagePercentFallbackAndResetsAtSnakeCase() throws {
        let json = """
        {
          "usage": {
            "rolling": { "usagePercent": 20.4, "resets_at": "2026-12-15T21:10:33Z" },
            "weekly": { "usage_percent": 80.6, "resets_at": "2026-12-21T00:00:00.000Z" }
          }
        }
        """

        let snapshot = try OpenCodeUsageParser.parseUsage(data: Data(json.utf8))

        XCTAssertEqual(snapshot.windows[0].usedPercent, 20)
        XCTAssertEqual(snapshot.windows[0].remainingPercent, 80)
        XCTAssertNotNil(snapshot.windows[0].resetsAt)
        XCTAssertEqual(snapshot.windows[1].usedPercent, 81)
        XCTAssertEqual(snapshot.windows[1].remainingPercent, 19)
    }

    func testClampsUsedPercentIntoRange() throws {
        let json = """
        {
          "usage": {
            "rolling": { "percent": 140 },
            "weekly": { "percent": -12 }
          }
        }
        """

        let snapshot = try OpenCodeUsageParser.parseUsage(data: Data(json.utf8))

        XCTAssertEqual(snapshot.windows[0].usedPercent, 100)
        XCTAssertEqual(snapshot.windows[0].remainingPercent, 0)
        XCTAssertEqual(snapshot.windows[1].usedPercent, 0)
        XCTAssertEqual(snapshot.windows[1].remainingPercent, 100)
        XCTAssertEqual(snapshot.headlineRemainingPercent, 0)
    }

    func testRejectsInvalidJSONAndEmptyUsage() {
        XCTAssertThrowsError(try OpenCodeUsageParser.parseUsage(data: Data("not json".utf8))) { error in
            XCTAssertEqual(error as? OpenCodeUsageError, .invalidResponse)
        }

        XCTAssertThrowsError(try OpenCodeUsageParser.parseUsage(data: Data("{}".utf8))) { error in
            XCTAssertEqual(error as? OpenCodeUsageError, .invalidResponse)
        }

        XCTAssertThrowsError(try OpenCodeUsageParser.parseUsage(data: Data("""
        { "usage": {} }
        """.utf8))) { error in
            XCTAssertEqual(error as? OpenCodeUsageError, .invalidResponse)
        }
    }

    func testParseExportedCredentialsPrefersActiveEntry() {
        let json = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode-go",
            "label": "Personal",
            "active": false,
            "value": { "type": "oauth", "access": "inactive-go-token" }
          },
          {
            "id": "cred_2",
            "integrationID": "opencode",
            "label": "Personal",
            "active": true,
            "value": { "type": "key", "key": "active-base-token" }
          }
        ]
        """

        XCTAssertEqual(
            OpenCodeUsageParser.parseExportedCredentials(data: Data(json.utf8)),
            "active-base-token"
        )
    }

    func testParseExportedCredentialsPrefersOpenCodeGoWhenBothActive() {
        let json = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode",
            "active": true,
            "value": { "type": "key", "key": "base-token" }
          },
          {
            "id": "cred_2",
            "integrationID": "opencode-go",
            "active": true,
            "value": { "type": "oauth", "access": "go-oauth-token" }
          }
        ]
        """

        XCTAssertEqual(
            OpenCodeUsageParser.parseExportedCredentials(data: Data(json.utf8)),
            "go-oauth-token"
        )
    }

    func testParseExportedCredentialsSupportsTopLevelTokenFields() {
        let json = """
        [
          {
            "id": "cred_1",
            "providerId": "OpenCode-Go",
            "active": true,
            "key": "top-level-key"
          },
          {
            "id": "cred_2",
            "provider_id": "opencode",
            "active": true,
            "secret": "top-level-secret"
          }
        ]
        """

        XCTAssertEqual(
            OpenCodeUsageParser.parseExportedCredentials(data: Data(json.utf8)),
            "top-level-key"
        )
        XCTAssertNil(OpenCodeUsageParser.parseExportedCredentials(data: Data("{}".utf8)))
    }

    func testParseExportedCredentialsReturnsNilWhenAllEntriesInactive() {
        let json = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode-go",
            "active": false,
            "value": { "type": "oauth", "access": "inactive-go-token" }
          },
          {
            "id": "cred_2",
            "integrationID": "opencode",
            "active": false,
            "value": { "type": "key", "key": "inactive-base-token" }
          }
        ]
        """

        XCTAssertNil(OpenCodeUsageParser.parseExportedCredentials(data: Data(json.utf8)))
    }

    func testParseExportedCredentialsAcceptsOmittedActive() {
        let omittedOnly = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode-go",
            "value": { "type": "oauth", "access": "omitted-active-token" }
          }
        ]
        """

        XCTAssertEqual(
            OpenCodeUsageParser.parseExportedCredentials(data: Data(omittedOnly.utf8)),
            "omitted-active-token"
        )

        let withActive = """
        [
          {
            "id": "cred_1",
            "integrationID": "opencode-go",
            "value": { "type": "oauth", "access": "omitted-active-token" }
          },
          {
            "id": "cred_2",
            "integrationID": "opencode",
            "active": true,
            "value": { "type": "key", "key": "active-base-token" }
          }
        ]
        """

        XCTAssertEqual(
            OpenCodeUsageParser.parseExportedCredentials(data: Data(withActive.utf8)),
            "active-base-token"
        )
    }

    func testParseAuthFilePrefersOpenCodeGo() {
        let json = """
        {
          "opencode": { "type": "api", "key": "base-key" },
          "opencode-go": { "type": "api", "key": "go-key" }
        }
        """

        XCTAssertEqual(OpenCodeUsageParser.parseAuthFile(data: Data(json.utf8)), "go-key")
    }

    func testParseAuthFileFallsBackToOpenCodeAndAccessToken() {
        let onlyBase = """
        {
          "opencode": { "type": "oauth", "access": "access-token" }
        }
        """

        XCTAssertEqual(OpenCodeUsageParser.parseAuthFile(data: Data(onlyBase.utf8)), "access-token")
        XCTAssertNil(OpenCodeUsageParser.parseAuthFile(data: Data("not json".utf8)))
    }
}
