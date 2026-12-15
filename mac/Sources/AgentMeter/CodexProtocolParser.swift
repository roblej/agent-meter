import Foundation

enum CodexProtocolParser {
    static func makeSnapshot(rateLimitsResult: [String: Any]) throws -> CodexUsageSnapshot {
        guard
            let rateLimit = preferredRateLimit(in: rateLimitsResult),
            let primary = parseWindow(rateLimit["primary"], id: "primary")
        else {
            throw CodexUsageError.invalidResponse
        }

        let secondary = parseWindow(rateLimit["secondary"], id: "secondary")

        return CodexUsageSnapshot(
            primary: primary,
            secondary: secondary,
            planType: rateLimit["planType"] as? String
        )
    }

    private static func parseWindow(_ raw: Any?, id: String) -> CodexUsageSnapshot.RateWindow? {
        guard
            let dict = raw as? [String: Any],
            let usedPercent = integer(dict["usedPercent"])
        else {
            return nil
        }
        return CodexUsageSnapshot.RateWindow(
            id: id,
            usedPercent: min(100, max(0, usedPercent)),
            windowDurationMinutes: int64(dict["windowDurationMins"]),
            resetsAt: int64(dict["resetsAt"]).map { Date(timeIntervalSince1970: TimeInterval($0)) }
        )
    }

    private static func preferredRateLimit(in result: [String: Any]) -> [String: Any]? {
        if
            let buckets = result["rateLimitsByLimitId"] as? [String: Any],
            let codex = buckets["codex"] as? [String: Any]
        {
            return codex
        }
        return result["rateLimits"] as? [String: Any]
    }

    private static func integer(_ value: Any?) -> Int? {
        if let value = value as? Int { return value }
        if let value = value as? NSNumber { return value.intValue }
        return nil
    }

    private static func int64(_ value: Any?) -> Int64? {
        if let value = value as? Int64 { return value }
        if let value = value as? Int { return Int64(value) }
        if let value = value as? NSNumber { return value.int64Value }
        return nil
    }
}
