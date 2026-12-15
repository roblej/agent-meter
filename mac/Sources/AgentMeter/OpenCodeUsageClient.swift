import Foundation

final class OpenCodeUsageClient: @unchecked Sendable {
    private static let usageURL = URL(string: "https://opencode.ai/zen/go/v1/usage")!
    private static let userAgent = "AgentMeter/1.0"
    private static let exportTimeout: TimeInterval = 5

    private let timeout: TimeInterval
    private let fileManager: FileManager
    private let session: URLSession

    init(
        timeout: TimeInterval = 15,
        fileManager: FileManager = .default,
        session: URLSession = .shared
    ) {
        self.timeout = timeout
        self.fileManager = fileManager
        self.session = session
    }

    func fetch() async throws -> OpenCodeUsageSnapshot {
        guard let token = await loadCredentials() else {
            throw OpenCodeUsageError.credentialsNotFound
        }

        var request = URLRequest(url: Self.usageURL, timeoutInterval: timeout)
        request.httpMethod = "GET"
        request.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        request.setValue(Self.userAgent, forHTTPHeaderField: "User-Agent")

        let data: Data
        let response: URLResponse
        do {
            (data, response) = try await session.data(for: request)
        } catch {
            throw OpenCodeUsageError.network(error.localizedDescription)
        }

        guard let httpResponse = response as? HTTPURLResponse else {
            throw OpenCodeUsageError.invalidResponse
        }

        switch httpResponse.statusCode {
        case 200...299:
            return try OpenCodeUsageParser.parseUsage(data: data, planType: "Go")
        case 401, 403:
            throw OpenCodeUsageError.unauthorized
        case 429:
            throw OpenCodeUsageError.rateLimited
        default:
            let message = extractServerMessage(from: data)
            throw OpenCodeUsageError.server(httpResponse.statusCode, message)
        }
    }

    private func loadCredentials() async -> String? {
        let environment = ProcessInfo.processInfo.environment
        for name in ["OPENCODE_GO_API_KEY", "OPENCODE_API_KEY", "OPENCODE_ZEN_API_KEY"] {
            if let token = nonEmpty(environment[name]) {
                return token
            }
        }

        if let token = await exportCredentialsFromCLI() {
            return token
        }

        let home = fileManager.homeDirectoryForCurrentUser.path
        let authPath = "\(home)/.local/share/opencode/auth.json"
        if let data = fileManager.contents(atPath: authPath),
           let token = OpenCodeUsageParser.parseAuthFile(data: data) {
            return token
        }

        return nil
    }

    private func exportCredentialsFromCLI() async -> String? {
        guard let executableURL = locateOpenCode() else { return nil }
        return await withCheckedContinuation { continuation in
            DispatchQueue.global(qos: .utility).async {
                continuation.resume(returning: self.runAuthExport(executableURL: executableURL))
            }
        }
    }

    private func runAuthExport(executableURL: URL) -> String? {
        let process = Process()
        let standardOutput = Pipe()
        let standardError = Pipe()
        let outputBuffer = OpenCodeDataBuffer()
        let completed = DispatchSemaphore(value: 0)
        let stdoutEOF = DispatchSemaphore(value: 0)

        process.executableURL = executableURL
        process.arguments = ["auth", "export"]
        process.standardOutput = standardOutput
        process.standardError = standardError
        process.environment = environmentForGUIApp()

        standardOutput.fileHandleForReading.readabilityHandler = { handle in
            let data = handle.availableData
            if data.isEmpty {
                handle.readabilityHandler = nil
                stdoutEOF.signal()
            } else {
                outputBuffer.append(data)
            }
        }

        // 오류 출력도 비워 파이프가 가득 차 프로세스가 멈추지 않게 합니다.
        standardError.fileHandleForReading.readabilityHandler = { handle in
            let data = handle.availableData
            if data.isEmpty {
                handle.readabilityHandler = nil
            }
        }

        process.terminationHandler = { _ in
            completed.signal()
        }

        do {
            try process.run()
        } catch {
            standardOutput.fileHandleForReading.readabilityHandler = nil
            standardError.fileHandleForReading.readabilityHandler = nil
            return nil
        }

        let waitResult = completed.wait(timeout: .now() + Self.exportTimeout)
        if waitResult == .timedOut {
            standardOutput.fileHandleForReading.readabilityHandler = nil
            standardError.fileHandleForReading.readabilityHandler = nil
            if process.isRunning {
                process.terminate()
            }
            return nil
        }

        _ = stdoutEOF.wait(timeout: .now() + 0.5)

        standardOutput.fileHandleForReading.readabilityHandler = nil
        standardError.fileHandleForReading.readabilityHandler = nil

        let stdoutData = outputBuffer.snapshot()
        return OpenCodeUsageParser.parseExportedCredentials(data: stdoutData)
    }

    private func locateOpenCode() -> URL? {
        var candidates: [String] = []
        if let configuredPath = nonEmpty(ProcessInfo.processInfo.environment["OPENCODE_PATH"]) {
            candidates.append(configuredPath)
        }

        let home = fileManager.homeDirectoryForCurrentUser.path
        candidates.append(contentsOf: [
            "\(home)/.opencode/bin/opencode",
            "\(home)/.local/bin/opencode",
            "/opt/homebrew/bin/opencode",
            "/usr/local/bin/opencode"
        ])

        let pathDirectories = inheritedPathDirectories()
        candidates.append(contentsOf: pathDirectories.map { "\($0)/opencode" })

        return deduplicated(candidates)
            .map(URL.init(fileURLWithPath:))
            .first { fileManager.isExecutableFile(atPath: $0.path) }
    }

    private func environmentForGUIApp() -> [String: String] {
        var environment = ProcessInfo.processInfo.environment
        let home = fileManager.homeDirectoryForCurrentUser.path
        let usefulPaths = [
            "\(home)/.opencode/bin",
            "\(home)/.local/bin",
            "/opt/homebrew/bin",
            "/usr/local/bin",
            "/usr/bin",
            "/bin",
            "/usr/sbin",
            "/sbin"
        ]
        let combinedPaths = deduplicated(usefulPaths + inheritedPathDirectories())
        environment["PATH"] = combinedPaths.joined(separator: ":")
        return environment
    }

    private func inheritedPathDirectories() -> [String] {
        guard let path = ProcessInfo.processInfo.environment["PATH"] else { return [] }
        return deduplicated(
            path.split(separator: ":", omittingEmptySubsequences: false)
                .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
                .filter { !$0.isEmpty }
        )
    }

    private func deduplicated(_ values: [String]) -> [String] {
        var seen = Set<String>()
        var result: [String] = []
        for value in values where seen.insert(value).inserted {
            result.append(value)
        }
        return result
    }

    private func extractServerMessage(from data: Data) -> String? {
        guard
            let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            return nil
        }
        if let error = object["error"] as? [String: Any], let message = error["message"] as? String {
            return message
        }
        return object["message"] as? String
    }

    private func nonEmpty(_ value: String?) -> String? {
        guard let trimmed = value?.trimmingCharacters(in: .whitespacesAndNewlines), !trimmed.isEmpty else {
            return nil
        }
        return trimmed
    }
}

private final class OpenCodeDataBuffer: @unchecked Sendable {
    private let lock = NSLock()
    private var data = Data()

    func append(_ chunk: Data) {
        lock.lock()
        data.append(chunk)
        lock.unlock()
    }

    func snapshot() -> Data {
        lock.lock()
        defer { lock.unlock() }
        return data
    }
}
