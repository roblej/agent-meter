import Foundation

enum AgentProvider: String, CaseIterable, Identifiable, Codable, Sendable {
    case codex
    case claude
    case agy
    case opencode

    var id: String { rawValue }

    var displayName: String {
        switch self {
        case .codex: return "Codex"
        case .claude: return "Claude"
        case .agy: return "Agy"
        case .opencode: return "OpenCode"
        }
    }
}

enum ProviderSnapshot: Equatable, Sendable {
    case codex(CodexUsageSnapshot)
    case claude(ClaudeUsageSnapshot)
    case agy(AgyUsageSnapshot)
    case opencode(OpenCodeUsageSnapshot)
}

struct ProviderState: Equatable {
    var snapshot: ProviderSnapshot?
    var isLoading: Bool = false
    var errorMessage: String?
    var lastUpdated: Date?
}

struct CodexUsageSnapshot: Equatable, Sendable {
    struct RateWindow: Equatable, Identifiable, Sendable {
        let id: String
        let usedPercent: Int
        let windowDurationMinutes: Int64?
        let resetsAt: Date?

        var remainingPercent: Int {
            max(0, 100 - usedPercent)
        }

        var label: String {
            guard let minutes = windowDurationMinutes else { return "사용 한도" }
            let days = minutes / (60 * 24)
            if days > 0 { return "\(days)일 한도" }
            let hours = minutes / 60
            if hours > 0 { return "\(hours)시간 한도" }
            return "\(minutes)분 한도"
        }

        var shortTag: String? {
            guard let minutes = windowDurationMinutes else { return nil }
            let days = minutes / (60 * 24)
            if days > 0 { return "\(days)d" }
            let hours = minutes / 60
            if hours > 0 { return "\(hours)h" }
            return "\(minutes)m"
        }
    }

    let primary: RateWindow
    let secondary: RateWindow?
    let planType: String?

    var usedPercent: Int {
        primary.usedPercent
    }

    var windowDurationMinutes: Int64? {
        primary.windowDurationMinutes
    }

    var resetsAt: Date? {
        primary.resetsAt
    }

    var remainingPercent: Int {
        primary.remainingPercent
    }

    var windowLabel: String {
        primary.label
    }

    var orderedWindows: [RateWindow] {
        [primary, secondary]
            .compactMap { $0 }
            .sorted { ($0.windowDurationMinutes ?? Int64.max) < ($1.windowDurationMinutes ?? Int64.max) }
    }

    var headlineRemainingPercent: Int {
        orderedWindows.map(\.remainingPercent).min() ?? primary.remainingPercent
    }

    var stackedReadout: [(label: String, remainingPercent: Int)]? {
        let windows = orderedWindows
        guard windows.count >= 2 else { return nil }
        return windows.prefix(2).map { window in
            (label: window.shortTag ?? window.label, remainingPercent: window.remainingPercent)
        }
    }
}

enum CodexUsageError: LocalizedError, Equatable {
    case codexNotFound
    case launchFailed(String)
    case timedOut
    case server(String)
    case invalidResponse

    var errorDescription: String? {
        switch self {
        case .codexNotFound:
            return "Codex CLI를 찾지 못했습니다. Codex 앱 또는 CLI 설치를 확인해 주세요."
        case .launchFailed(let message):
            return "Codex 사용량 조회를 시작하지 못했습니다: \(message)"
        case .timedOut:
            return "Codex 사용량 응답 시간이 초과되었습니다."
        case .server(let message):
            return "Codex가 오류를 반환했습니다: \(message)"
        case .invalidResponse:
            return "Codex 사용량 응답 형식을 해석하지 못했습니다."
        }
    }
}

struct ClaudeUsageSnapshot: Equatable, Sendable {
    struct QuotaWindow: Equatable, Identifiable, Sendable {
        let id: String
        let label: String
        let utilization: Double
        let resetsAt: Date?

        var usedPercent: Int {
            min(100, max(0, Int(utilization.rounded())))
        }

        var remainingPercent: Int {
            max(0, 100 - usedPercent)
        }
    }

    struct ExtraUsage: Equatable, Sendable {
        let isEnabled: Bool
        let monthlyLimit: Double?
        let usedCredits: Double?
        let utilization: Double?

        var usedPercent: Int? {
            guard let utilization else { return nil }
            return min(100, max(0, Int(utilization.rounded())))
        }
    }

    let planType: String?
    let primaryWindows: [QuotaWindow]
    let modelWindows: [QuotaWindow]
    let extraUsage: ExtraUsage?

    var allWindows: [QuotaWindow] {
        primaryWindows + modelWindows
    }

    var mostConstrainedWindow: QuotaWindow? {
        allWindows.min { lhs, rhs in
            if lhs.remainingPercent != rhs.remainingPercent {
                return lhs.remainingPercent < rhs.remainingPercent
            }
            return lhs.utilization > rhs.utilization
        }
    }

    var headlineRemainingPercent: Int {
        mostConstrainedWindow?.remainingPercent ?? 100
    }

    var headlineUsedPercent: Int {
        max(0, 100 - headlineRemainingPercent)
    }

    var fiveHourRemainingPercent: Int? {
        primaryWindows.first(where: { $0.id == "five_hour" })?.remainingPercent
    }

    var weeklyRemainingPercent: Int? {
        primaryWindows.first(where: { $0.id == "seven_day" })?.remainingPercent
    }

    var stackedReadout: [(label: String, remainingPercent: Int)]? {
        guard let fiveHour = fiveHourRemainingPercent,
              let weekly = weeklyRemainingPercent else {
            return nil
        }
        return [("5h", fiveHour), ("7d", weekly)]
    }
}

enum ClaudeUsageError: LocalizedError, Equatable {
    case credentialsNotFound
    case unauthorized
    case rateLimited
    case network(String)
    case server(Int, String?)
    case invalidResponse

    var errorDescription: String? {
        switch self {
        case .credentialsNotFound:
            return "Claude Code 로그인 정보를 찾지 못했습니다. 터미널에서 claude 로그인을 확인해 주세요."
        case .unauthorized:
            return "Claude Code 인증이 만료되었습니다. 터미널에서 claude를 실행해 다시 로그인해 주세요."
        case .rateLimited:
            return "요청이 너무 많아 잠시 제한되었습니다. 잠시 후 자동으로 다시 조회합니다."
        case .network(let message):
            return "Claude 사용량 조회에 실패했습니다: \(message)"
        case .server(let code, let message):
            if let message, !message.isEmpty {
                return "Claude API 오류 (\(code)): \(message)"
            }
            return "Claude API가 오류(\(code))를 반환했습니다."
        case .invalidResponse:
            return "Claude 사용량 응답 형식을 해석하지 못했습니다."
        }
    }
}

struct AgyUsageSnapshot: Equatable, Sendable {
    struct QuotaBucket: Equatable, Identifiable, Sendable {
        let id: String
        let name: String
        let description: String?
        let window: String
        let remainingFraction: Double
        let resetsAt: Date?

        var remainingPercent: Int {
            let clamped = min(1.0, max(0.0, remainingFraction))
            return min(100, max(0, Int((clamped * 100).rounded())))
        }

        var usedPercent: Int {
            max(0, 100 - remainingPercent)
        }

        var windowLabel: String {
            switch window.lowercased() {
            case "5h":
                return "5시간 한도"
            case "weekly":
                return "주간 한도"
            default:
                return name
            }
        }
    }

    struct ModelGroup: Equatable, Identifiable, Sendable {
        let id: String
        let name: String
        let description: String?
        let buckets: [QuotaBucket]

        var highestUsedPercent: Int {
            buckets.map(\.usedPercent).max() ?? 0
        }
    }

    let description: String?
    let groups: [ModelGroup]

    var allBuckets: [QuotaBucket] {
        groups.flatMap(\.buckets)
    }

    var geminiGroup: ModelGroup? {
        groups.first { group in
            group.name.localizedCaseInsensitiveContains("gemini")
                || group.buckets.contains { $0.id.localizedCaseInsensitiveContains("gemini") }
        }
    }

    private var statusBuckets: [QuotaBucket] {
        geminiGroup?.buckets ?? allBuckets
    }

    var highestUsedBucket: QuotaBucket? {
        statusBuckets.max { lhs, rhs in
            if lhs.usedPercent != rhs.usedPercent {
                return lhs.usedPercent < rhs.usedPercent
            }
            return lhs.remainingFraction > rhs.remainingFraction
        }
    }

    var headlineUsedPercent: Int {
        highestUsedBucket?.usedPercent ?? 0
    }

    var headlineRemainingPercent: Int {
        max(0, 100 - headlineUsedPercent)
    }

    var fiveHourRemainingPercent: Int? {
        statusBuckets
            .filter { $0.window.lowercased() == "5h" }
            .map(\.remainingPercent)
            .min()
    }

    var weeklyRemainingPercent: Int? {
        statusBuckets
            .filter { $0.window.lowercased() == "weekly" }
            .map(\.remainingPercent)
            .min()
    }
}

enum AgyUsageError: LocalizedError, Equatable {
    case agyNotFound
    case launchFailed(String)
    case timedOut
    case commandFailed(String)
    case invalidResponse

    var errorDescription: String? {
        switch self {
        case .agyNotFound:
            return "agy CLI를 찾지 못했습니다. Antigravity CLI 설치 또는 AGY_PATH 설정을 확인해 주세요."
        case .launchFailed(let message):
            return "Agy 사용량 조회를 시작하지 못했습니다: \(message)"
        case .timedOut:
            return "Agy 사용량 응답 시간이 초과되었습니다."
        case .commandFailed(let message):
            return "Agy가 오류를 반환했습니다: \(message)"
        case .invalidResponse:
            return "Agy 사용량 응답 형식을 해석하지 못했습니다."
        }
    }
}

struct OpenCodeUsageSnapshot: Equatable, Sendable {
    struct QuotaWindow: Equatable, Identifiable, Sendable {
        let id: String
        let label: String
        let usedPercent: Int
        let status: String?
        let resetsAt: Date?

        var remainingPercent: Int {
            max(0, 100 - usedPercent)
        }
    }

    let planType: String?
    let windows: [QuotaWindow]

    var mostConstrainedWindow: QuotaWindow? {
        windows.min { lhs, rhs in
            if lhs.remainingPercent != rhs.remainingPercent {
                return lhs.remainingPercent < rhs.remainingPercent
            }
            return lhs.usedPercent > rhs.usedPercent
        }
    }

    var headlineRemainingPercent: Int {
        mostConstrainedWindow?.remainingPercent ?? 100
    }

    var headlineUsedPercent: Int {
        max(0, 100 - headlineRemainingPercent)
    }

    var rollingRemainingPercent: Int? {
        windows.first(where: { $0.id == "rolling" })?.remainingPercent
    }

    var weeklyRemainingPercent: Int? {
        windows.first(where: { $0.id == "weekly" })?.remainingPercent
    }

    var monthlyRemainingPercent: Int? {
        windows.first(where: { $0.id == "monthly" })?.remainingPercent
    }

    var stackedReadout: [(label: String, remainingPercent: Int)]? {
        guard let rolling = rollingRemainingPercent,
              let weekly = weeklyRemainingPercent else {
            return nil
        }
        return [("5h", rolling), ("7d", weekly)]
    }
}

enum OpenCodeUsageError: LocalizedError, Equatable {
    case credentialsNotFound
    case unauthorized
    case rateLimited
    case network(String)
    case server(Int, String?)
    case invalidResponse

    var errorDescription: String? {
        switch self {
        case .credentialsNotFound:
            return "OpenCode 로그인 정보를 찾지 못했습니다. 터미널에서 opencode auth login을 실행해 주세요."
        case .unauthorized:
            return "OpenCode 인증이 만료되었습니다. 터미널에서 opencode auth login을 실행해 다시 로그인해 주세요."
        case .rateLimited:
            return "요청이 너무 많아 잠시 제한되었습니다. 잠시 후 자동으로 다시 조회합니다."
        case .network(let message):
            return "OpenCode 사용량 조회에 실패했습니다: \(message)"
        case .server(let code, let message):
            if let message, !message.isEmpty {
                return "OpenCode API 오류 (\(code)): \(message)"
            }
            return "OpenCode API가 오류(\(code))를 반환했습니다."
        case .invalidResponse:
            return "OpenCode 사용량 응답 형식을 해석하지 못했습니다."
        }
    }
}
