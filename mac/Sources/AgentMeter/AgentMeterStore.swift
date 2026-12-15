import Foundation

@MainActor
final class AgentMeterStore: ObservableObject {
    typealias FetchHandler = @Sendable (AgentProvider) async throws -> ProviderSnapshot

    static let visibleProvidersKey = "visibleMenuBarProviders"

    @Published private(set) var states: [AgentProvider: ProviderState]
    @Published private(set) var visibleProviders: Set<AgentProvider>

    private let defaults: UserDefaults
    private let fetchHandler: FetchHandler

    init(
        defaults: UserDefaults = .standard,
        fetchHandler: FetchHandler? = nil
    ) {
        self.defaults = defaults
        let initialVisible = Self.loadVisibleProviders(from: defaults)
        self.visibleProviders = initialVisible

        var initialStates: [AgentProvider: ProviderState] = [:]
        for provider in AgentProvider.allCases {
            initialStates[provider] = ProviderState()
        }
        self.states = initialStates

        if let fetchHandler {
            self.fetchHandler = fetchHandler
        } else {
            let codexClient = CodexUsageClient()
            let claudeClient = ClaudeUsageClient()
            let agyClient = AgyUsageClient()
            let openCodeClient = OpenCodeUsageClient()
            self.fetchHandler = { provider in
                switch provider {
                case .codex:
                    return .codex(try await codexClient.fetch())
                case .claude:
                    return .claude(try await claudeClient.fetch())
                case .agy:
                    return .agy(try await agyClient.fetch())
                case .opencode:
                    return .opencode(try await openCodeClient.fetch())
                }
            }
        }
    }

    var orderedVisibleProviders: [AgentProvider] {
        AgentProvider.allCases.filter { visibleProviders.contains($0) }
    }

    var isAnyLoading: Bool {
        AgentProvider.allCases.contains { state(for: $0).isLoading }
    }

    var isAnyVisibleLoading: Bool {
        orderedVisibleProviders.contains { state(for: $0).isLoading }
    }

    func state(for provider: AgentProvider) -> ProviderState {
        states[provider] ?? ProviderState()
    }

    func canHide(_ provider: AgentProvider) -> Bool {
        visibleProviders.count > 1 || !visibleProviders.contains(provider)
    }

    func setVisible(_ isVisible: Bool, for provider: AgentProvider) {
        if isVisible {
            guard !visibleProviders.contains(provider) else { return }
            visibleProviders.insert(provider)
            persistVisibleProviders()

            let current = state(for: provider)
            if current.snapshot == nil && !current.isLoading {
                Task { await refresh(provider) }
            }
        } else {
            guard visibleProviders.contains(provider), visibleProviders.count > 1 else { return }
            visibleProviders.remove(provider)
            persistVisibleProviders()
        }
    }

    func toggleVisibility(for provider: AgentProvider) {
        setVisible(!visibleProviders.contains(provider), for: provider)
    }

    func refresh(_ provider: AgentProvider) async {
        guard !state(for: provider).isLoading else { return }

        var next = state(for: provider)
        next.isLoading = true
        next.errorMessage = nil
        states[provider] = next

        defer {
            var finished = state(for: provider)
            finished.isLoading = false
            states[provider] = finished
        }

        do {
            let snapshot = try await fetchHandler(provider)
            var updated = state(for: provider)
            updated.snapshot = snapshot
            updated.lastUpdated = Date()
            states[provider] = updated
        } catch {
            var failed = state(for: provider)
            failed.errorMessage = (error as? LocalizedError)?.errorDescription ?? error.localizedDescription
            states[provider] = failed
        }
    }

    func refreshVisible() async {
        let targets = orderedVisibleProviders
        await withTaskGroup(of: Void.self) { group in
            for provider in targets {
                group.addTask { await self.refresh(provider) }
            }
        }
    }

    func refreshAll() async {
        await withTaskGroup(of: Void.self) { group in
            for provider in AgentProvider.allCases {
                group.addTask { await self.refresh(provider) }
            }
        }
    }

    private func persistVisibleProviders() {
        let rawValues = orderedVisibleProviders.map(\.rawValue)
        defaults.set(rawValues, forKey: Self.visibleProvidersKey)
    }

    private static func loadVisibleProviders(from defaults: UserDefaults) -> Set<AgentProvider> {
        guard let stored = defaults.stringArray(forKey: visibleProvidersKey) else {
            return Set(AgentProvider.allCases)
        }
        let parsed = Set(stored.compactMap(AgentProvider.init(rawValue:)))
        return parsed.isEmpty ? Set(AgentProvider.allCases) : parsed
    }
}
