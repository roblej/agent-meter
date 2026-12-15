import Foundation

enum OpenCodeUsageParser {
    private struct UsageResponsePayload: Decodable {
        let usage: UsagePayload?
    }

    private struct UsagePayload: Decodable {
        let rolling: WindowPayload?
        let weekly: WindowPayload?
        let monthly: WindowPayload?
    }

    private struct WindowPayload: Decodable {
        let status: String?
        let percent: Double?
        let usagePercent: Double?
        let usagePercentSnake: Double?
        let resetsAt: String?
        let resetsAtSnake: String?

        enum CodingKeys: String, CodingKey {
            case status
            case percent
            case usagePercent
            case usagePercentSnake = "usage_percent"
            case resetsAt
            case resetsAtSnake = "resets_at"
        }

        var usedPercentValue: Double? {
            percent ?? usagePercent ?? usagePercentSnake
        }

        var resetsAtValue: String? {
            resetsAt ?? resetsAtSnake
        }
    }

    static func parseUsage(data: Data, planType: String? = "Go") throws -> OpenCodeUsageSnapshot {
        let payload: UsageResponsePayload
        do {
            payload = try JSONDecoder().decode(UsageResponsePayload.self, from: data)
        } catch {
            throw OpenCodeUsageError.invalidResponse
        }

        guard let usage = payload.usage else {
            throw OpenCodeUsageError.invalidResponse
        }

        var windows: [OpenCodeUsageSnapshot.QuotaWindow] = []
        if let window = makeWindow(id: "rolling", label: "5시간 한도", payload: usage.rolling) {
            windows.append(window)
        }
        if let window = makeWindow(id: "weekly", label: "주간 한도", payload: usage.weekly) {
            windows.append(window)
        }
        if let window = makeWindow(id: "monthly", label: "월간 한도", payload: usage.monthly) {
            windows.append(window)
        }

        guard !windows.isEmpty else {
            throw OpenCodeUsageError.invalidResponse
        }

        return OpenCodeUsageSnapshot(planType: nonEmpty(planType), windows: windows)
    }

    static func parseExportedCredentials(data: Data) -> String? {
        guard let raw = try? JSONSerialization.jsonObject(with: data) as? [[String: Any]] else {
            return nil
        }

        struct Candidate {
            let token: String
            let isActive: Bool
            let isGo: Bool
            let index: Int
        }

        var candidates: [Candidate] = []
        for (index, entry) in raw.enumerated() {
            var matched = false
            var isGo = false
            for field in ["integrationID", "providerId", "provider_id", "id"] {
                guard let value = nonEmpty(entry[field] as? String)?.lowercased() else {
                    continue
                }
                if value == "opencode-go" {
                    matched = true
                    isGo = true
                } else if value == "opencode" {
                    matched = true
                }
            }
            guard matched else { continue }

            let value = entry["value"] as? [String: Any]
            let token = nonEmpty(value?["access"] as? String)
                ?? nonEmpty(value?["key"] as? String)
                ?? nonEmpty(entry["access"] as? String)
                ?? nonEmpty(entry["key"] as? String)
                ?? nonEmpty(entry["secret"] as? String)
            guard let token else { continue }

            let activeFlag = entry["active"] as? Bool
            if activeFlag == false { continue }
            let isActive = activeFlag ?? false
            candidates.append(Candidate(token: token, isActive: isActive, isGo: isGo, index: index))
        }

        let best = candidates.sorted { lhs, rhs in
            if lhs.isActive != rhs.isActive {
                return lhs.isActive && !rhs.isActive
            }
            if lhs.isGo != rhs.isGo {
                return lhs.isGo && !rhs.isGo
            }
            return lhs.index < rhs.index
        }.first
        return best?.token
    }

    static func parseAuthFile(data: Data) -> String? {
        guard let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return nil
        }

        for target in ["opencode-go", "opencode"] {
            for (key, value) in object where key.lowercased() == target {
                let token: String?
                if let dictionary = value as? [String: Any] {
                    token = nonEmpty(dictionary["access"] as? String)
                        ?? nonEmpty(dictionary["key"] as? String)
                } else {
                    token = nonEmpty(value as? String)
                }
                if let token {
                    return token
                }
            }
        }
        return nil
    }

    private static func makeWindow(
        id: String,
        label: String,
        payload: WindowPayload?
    ) -> OpenCodeUsageSnapshot.QuotaWindow? {
        guard let payload, let used = payload.usedPercentValue else { return nil }
        let clamped = min(100, max(0, used))
        return OpenCodeUsageSnapshot.QuotaWindow(
            id: id,
            label: label,
            usedPercent: Int(clamped.rounded()),
            status: nonEmpty(payload.status),
            resetsAt: parseDate(payload.resetsAtValue)
        )
    }

    private static func parseDate(_ raw: String?) -> Date? {
        guard let raw = nonEmpty(raw) else { return nil }

        let fractionalFormatter = ISO8601DateFormatter()
        fractionalFormatter.formatOptions = [.withInternetDateTime, .withFractionalSeconds]

        let standardFormatter = ISO8601DateFormatter()
        standardFormatter.formatOptions = [.withInternetDateTime]

        let parsed = fractionalFormatter.date(from: raw) ?? standardFormatter.date(from: raw)
        guard let date = parsed, date.timeIntervalSince1970 > 1 else {
            return nil
        }
        return date
    }

    private static func nonEmpty(_ value: String?) -> String? {
        guard let trimmed = value?.trimmingCharacters(in: .whitespacesAndNewlines), !trimmed.isEmpty else {
            return nil
        }
        return trimmed
    }
}
