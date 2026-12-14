import AppKit
import ServiceManagement
import SwiftUI

struct MenuContentView: View {
    @ObservedObject var store: AgentMeterStore
    @State private var launchAtLogin = SMAppService.mainApp.status == .enabled
    @State private var loginItemError: String?
    @State private var isDailyUsageInfoPresented = false
    @State private var isPolicyInfoPresented = false
    @State private var selectedGroupInfoID: String?

    var body: some View {
        VStack(spacing: 12) {
            header

            ViewThatFits(in: .vertical) {
                providersStack
                ScrollView(.vertical) {
                    providersStack
                }
                .frame(height: 580)
            }
            .frame(maxHeight: 580)

            footer
        }
        .padding(14)
        .frame(width: 380)
        .fixedSize(horizontal: false, vertical: true)
    }

    private var header: some View {
        HStack(spacing: 10) {
            Image(nsImage: NSApplication.shared.applicationIconImage)
                .resizable()
                .interpolation(.high)
                .scaledToFit()
                .frame(width: 28, height: 28)

            VStack(alignment: .leading, spacing: 1) {
                Text("Agent Meter")
                    .font(.headline)
                Text(store.isAnyVisibleLoading ? "사용량 업데이트 중" : "에이전트 사용량 한눈에 보기")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }

            Spacer()
        }
    }

    private var providersStack: some View {
        VStack(spacing: 12) {
            ForEach(Array(store.orderedVisibleProviders.enumerated()), id: \.element.id) { index, provider in
                if index > 0 {
                    Divider()
                }
                providerSection(for: provider)
            }
        }
    }

    private func providerSection(for provider: AgentProvider) -> some View {
        let state = store.state(for: provider)

        return VStack(alignment: .leading, spacing: 8) {
            sectionHeader(for: provider, state: state)

            if let snapshot = state.snapshot {
                providerBody(snapshot)
            } else if state.isLoading {
                inlineLoadingRow(for: provider)
            } else {
                inlineEmptyRow(for: provider)
            }

            if let error = state.errorMessage {
                errorView(error)
            }
        }
    }

    private func sectionHeader(
        for provider: AgentProvider,
        state: ProviderState
    ) -> some View {
        HStack(spacing: 6) {
            Text(provider.displayName)
                .font(.subheadline.weight(.bold))

            sectionAccessory(for: state.snapshot)

            Spacer()

            if let statusText = sectionStatusText(for: state) {
                Text(statusText)
                    .font(.caption2)
                    .foregroundStyle(.secondary)
            }

            Button {
                Task { await store.refresh(provider) }
            } label: {
                Image(systemName: "arrow.clockwise")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            .buttonStyle(.plain)
            .disabled(state.isLoading)
            .accessibilityLabel("\(provider.displayName) 새로고침")
        }
    }

    @ViewBuilder
    private func sectionAccessory(for snapshot: ProviderSnapshot?) -> some View {
        switch snapshot {
        case .codex(let codex):
            if let plan = codex.planType {
                Text(plan.uppercased())
                    .font(.caption2.weight(.bold))
                    .padding(.horizontal, 7)
                    .padding(.vertical, 2)
                    .background(.blue.opacity(0.12), in: Capsule())
                    .foregroundStyle(.blue)
            }
        case .claude(let claude):
            if let plan = claude.planType {
                Text(plan.uppercased())
                    .font(.caption2.weight(.bold))
                    .padding(.horizontal, 7)
                    .padding(.vertical, 2)
                    .background(.orange.opacity(0.14), in: Capsule())
                    .foregroundStyle(.orange)
            }
        case .agy(let agy):
            if let policy = agy.description {
                Button {
                    isPolicyInfoPresented.toggle()
                } label: {
                    Image(systemName: "info.circle")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .accessibilityLabel("사용량 정책 안내")
                .popover(isPresented: $isPolicyInfoPresented, arrowEdge: .bottom) {
                    VStack(alignment: .leading, spacing: 8) {
                        Text("Antigravity 한도 안내")
                            .font(.headline)
                        Text(policy)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                    }
                    .padding(14)
                    .frame(width: 300, alignment: .leading)
                }
            }
        case nil:
            EmptyView()
        }
    }

    private func sectionStatusText(for state: ProviderState) -> String? {
        if state.isLoading {
            return "업데이트 중"
        }
        if let lastUpdated = state.lastUpdated {
            return "업데이트 \(lastUpdated.formatted(date: .omitted, time: .shortened))"
        }
        return nil
    }

    @ViewBuilder
    private func providerBody(_ snapshot: ProviderSnapshot) -> some View {
        switch snapshot {
        case .codex(let codex):
            VStack(spacing: 8) {
                codexUsageCard(codex)
                codexTokenCards(codex)
            }
        case .claude(let claude):
            VStack(spacing: 8) {
                if !claude.primaryWindows.isEmpty {
                    claudeWindowSection(title: "전체 사용 한도", windows: claude.primaryWindows)
                }
                if !claude.modelWindows.isEmpty {
                    claudeWindowSection(title: "모델별 주간 한도", windows: claude.modelWindows)
                }
                if let extra = claude.extraUsage, extra.isEnabled {
                    claudeExtraUsageCard(extra)
                }
            }
        case .agy(let agy):
            VStack(spacing: 8) {
                ForEach(agy.groups) { group in
                    agyGroupCard(group)
                }
            }
        }
    }

    @ViewBuilder
    private func codexUsageCard(_ snapshot: CodexUsageSnapshot) -> some View {
        let windows = snapshot.orderedWindows
        if windows.count > 1 {
            HStack(spacing: 8) {
                ForEach(windows) { window in
                    quotaCard(
                        label: window.label,
                        remainingPercent: window.remainingPercent,
                        resetsAt: window.resetsAt
                    )
                }
            }
            .padding(10)
            .background(.quaternary.opacity(0.55), in: RoundedRectangle(cornerRadius: 12))
        } else {
            HStack(spacing: 14) {
                progressRing(
                    percent: snapshot.remainingPercent,
                    size: 52,
                    lineWidth: 5,
                    fontSize: 13
                )

                VStack(alignment: .leading, spacing: 4) {
                    Text(snapshot.windowLabel)
                        .font(.caption.weight(.semibold))
                        .foregroundStyle(.secondary)
                    Text("\(snapshot.remainingPercent)% 남음")
                        .font(.headline.weight(.bold))
                    if let resetsAt = snapshot.resetsAt {
                        Text("초기화까지 \(resetsAt, style: .relative)")
                            .font(.caption2)
                            .foregroundStyle(.secondary)
                    }
                }

                Spacer()
            }
            .padding(10)
            .background(.quaternary.opacity(0.55), in: RoundedRectangle(cornerRadius: 12))
        }
    }

    private func codexTokenCards(_ snapshot: CodexUsageSnapshot) -> some View {
        HStack(spacing: 8) {
            codexMetricCard(
                title: "일일 토큰",
                value: compact(snapshot.todayTokens),
                icon: "bolt.fill",
                color: .orange,
                infoText: "OpenAI 일일 사용량은 태평양 시간(PT) 기준으로 집계됩니다. 한국 시간으로는 오후 4시(서머타임) 또는 오후 5시에 날짜가 변경됩니다."
            )
            codexMetricCard(
                title: "누적 토큰",
                value: snapshot.lifetimeTokens.map(compact) ?? "-",
                icon: "sum",
                color: .purple
            )
            codexMetricCard(
                title: "연속 사용",
                value: snapshot.currentStreakDays.map { "\($0)일" } ?? "-",
                icon: "flame.fill",
                color: .red
            )
        }
    }

    private func codexMetricCard(
        title: String,
        value: String,
        icon: String,
        color: Color,
        infoText: String? = nil
    ) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Image(systemName: icon)
                .font(.caption)
                .foregroundStyle(color)
            Text(value)
                .font(.subheadline.weight(.bold))
                .lineLimit(1)
                .minimumScaleFactor(0.7)
            HStack(spacing: 3) {
                Text(title)
                if let infoText {
                    Button {
                        isDailyUsageInfoPresented.toggle()
                    } label: {
                        Image(systemName: "info.circle")
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("일일 토큰 집계 기준")
                    .popover(isPresented: $isDailyUsageInfoPresented, arrowEdge: .bottom) {
                        VStack(alignment: .leading, spacing: 10) {
                            Text("일일 토큰 집계 기준")
                                .font(.headline)
                            Text(infoText)
                                .font(.callout)
                                .foregroundStyle(.secondary)
                        }
                        .padding(14)
                        .frame(width: 280, alignment: .leading)
                        .onDisappear {
                            isDailyUsageInfoPresented = false
                        }
                    }
                }
            }
            .font(.caption2)
            .foregroundStyle(.secondary)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(9)
        .background(.quaternary.opacity(0.4), in: RoundedRectangle(cornerRadius: 10))
    }

    private func claudeWindowSection(title: String, windows: [ClaudeUsageSnapshot.QuotaWindow]) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title)
                .font(.caption.weight(.semibold))
                .foregroundStyle(.secondary)

            HStack(spacing: 8) {
                ForEach(windows) { window in
                    quotaCard(
                        label: window.label,
                        remainingPercent: window.remainingPercent,
                        resetsAt: window.resetsAt
                    )
                }
            }
        }
        .padding(10)
        .background(.quaternary.opacity(0.55), in: RoundedRectangle(cornerRadius: 12))
    }

    private func claudeExtraUsageCard(_ extra: ClaudeUsageSnapshot.ExtraUsage) -> some View {
        HStack(spacing: 8) {
            Image(systemName: "plus.circle.fill")
                .foregroundStyle(.orange)
            VStack(alignment: .leading, spacing: 2) {
                Text("추가 사용량(Extra Usage) 활성화됨")
                    .font(.caption.weight(.semibold))
                if let used = extra.usedCredits, let limit = extra.monthlyLimit {
                    Text(String(format: "사용 %.2f / 한도 %.2f", used, limit))
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                } else if let percent = extra.usedPercent {
                    Text("\(percent)% 사용")
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                }
            }
            Spacer()
        }
        .padding(9)
        .background(.quaternary.opacity(0.45), in: RoundedRectangle(cornerRadius: 10))
    }

    private func agyGroupCard(_ group: AgyUsageSnapshot.ModelGroup) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 6) {
                Text(group.name)
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(.secondary)

                if let description = group.description {
                    Button {
                        selectedGroupInfoID = selectedGroupInfoID == group.id ? nil : group.id
                    } label: {
                        Image(systemName: "info.circle")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("\(group.name) 포함 모델")
                    .popover(
                        isPresented: Binding(
                            get: { selectedGroupInfoID == group.id },
                            set: { isPresented in
                                if !isPresented && selectedGroupInfoID == group.id {
                                    selectedGroupInfoID = nil
                                }
                            }
                        ),
                        arrowEdge: .bottom
                    ) {
                        VStack(alignment: .leading, spacing: 8) {
                            Text(group.name)
                                .font(.headline)
                            Text(description)
                                .font(.callout)
                                .foregroundStyle(.secondary)
                        }
                        .padding(14)
                        .frame(width: 280, alignment: .leading)
                    }
                }

                Spacer()
            }

            HStack(spacing: 8) {
                ForEach(group.buckets) { bucket in
                    quotaCard(
                        label: bucket.windowLabel,
                        remainingPercent: bucket.remainingPercent,
                        resetsAt: bucket.resetsAt
                    )
                }
            }
        }
        .padding(10)
        .background(.quaternary.opacity(0.55), in: RoundedRectangle(cornerRadius: 12))
    }

    private func quotaCard(label: String, remainingPercent: Int, resetsAt: Date?) -> some View {
        HStack(spacing: 8) {
            progressRing(
                percent: remainingPercent,
                size: 40,
                lineWidth: 4,
                fontSize: 10.5
            )

            VStack(alignment: .leading, spacing: 2) {
                Text(label)
                    .font(.caption2.weight(.semibold))
                    .foregroundStyle(.secondary)

                Text("\(remainingPercent)% 남음")
                    .font(.subheadline.weight(.bold))
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)

                if let resetsAt {
                    Text("\(resetsAt, style: .relative)")
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .minimumScaleFactor(0.75)
                } else {
                    Text("사용 내역 없음")
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            }
            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(8)
        .background(.background.opacity(0.6), in: RoundedRectangle(cornerRadius: 9))
    }

    private func inlineLoadingRow(for provider: AgentProvider) -> some View {
        HStack(spacing: 8) {
            ProgressView()
                .controlSize(.small)
            Text("불러오는 중…")
                .font(.caption)
                .foregroundStyle(.secondary)
            Spacer()
        }
        .padding(.horizontal, 10)
        .frame(maxWidth: .infinity, minHeight: 36)
        .background(.quaternary.opacity(0.35), in: RoundedRectangle(cornerRadius: 10))
    }

    private func inlineEmptyRow(for provider: AgentProvider) -> some View {
        HStack(spacing: 8) {
            Text("아직 불러온 사용량이 없습니다.")
                .font(.caption)
                .foregroundStyle(.secondary)
            Spacer()
            Button("불러오기") {
                Task { await store.refresh(provider) }
            }
            .controlSize(.small)
        }
        .padding(.horizontal, 10)
        .frame(maxWidth: .infinity, minHeight: 36)
        .background(.quaternary.opacity(0.35), in: RoundedRectangle(cornerRadius: 10))
    }

    private func errorView(_ message: String) -> some View {
        HStack(alignment: .top, spacing: 8) {
            Image(systemName: "exclamationmark.triangle.fill")
                .font(.caption)
                .foregroundStyle(.orange)
            Text(message)
                .font(.caption)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
        }
        .padding(8)
        .background(.orange.opacity(0.1), in: RoundedRectangle(cornerRadius: 9))
    }

    private var footer: some View {
        VStack(spacing: 8) {
            Divider()
            HStack(spacing: 8) {
                Button {
                    Task { await store.refreshVisible() }
                } label: {
                    Label("새로고침", systemImage: "arrow.clockwise")
                }
                .disabled(store.isAnyVisibleLoading)

                Spacer()

                let hiddenCount = AgentProvider.allCases.count - store.visibleProviders.count
                Menu {
                    Section("에이전트 숨기기 (최소 1개 표시)") {
                        ForEach(AgentProvider.allCases) { provider in
                            let isHidden = !store.visibleProviders.contains(provider)
                            Toggle(
                                provider.displayName,
                                isOn: Binding(
                                    get: { isHidden },
                                    set: { store.setVisible(!$0, for: provider) }
                                )
                            )
                            .disabled(!isHidden && !store.canHide(provider))
                        }
                    }
                } label: {
                    Label(hiddenCount > 0 ? "숨기기 (\(hiddenCount))" : "숨기기", systemImage: "eye.slash")
                        .font(.caption)
                }
                .menuStyle(.borderlessButton)
                .fixedSize()

                Menu {
                    Button {
                        toggleLaunchAtLogin()
                    } label: {
                        Label(
                            launchAtLogin ? "로그인 시 실행 끄기" : "로그인 시 실행",
                            systemImage: launchAtLogin ? "checkmark.circle.fill" : "circle"
                        )
                    }
                    Divider()
                    Button("Agent Meter 종료") {
                        NSApplication.shared.terminate(nil)
                    }
                } label: {
                    Image(systemName: "ellipsis.circle")
                }
                .menuStyle(.borderlessButton)
                .fixedSize()
            }

            if let loginItemError {
                Text(loginItemError)
                    .font(.caption2)
                    .foregroundStyle(.red)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
    }

    private func compact(_ value: Int64) -> String {
        value.formatted(.number.notation(.compactName).precision(.fractionLength(0...1)))
    }

    private func progressRing(
        percent: Int,
        size: CGFloat,
        lineWidth: CGFloat,
        fontSize: CGFloat
    ) -> some View {
        let clamped = min(100, max(0, percent))
        return ZStack {
            Circle()
                .stroke(Color.primary.opacity(0.12), lineWidth: lineWidth)
                .padding(lineWidth / 2)

            Circle()
                .trim(from: 0, to: CGFloat(clamped) / 100.0)
                .stroke(
                    gaugeColor(forRemaining: clamped),
                    style: StrokeStyle(lineWidth: lineWidth, lineCap: .round)
                )
                .rotationEffect(.degrees(-90))
                .padding(lineWidth / 2)

            Text("\(clamped)%")
                .font(.system(size: fontSize, weight: .bold, design: .rounded))
                .monospacedDigit()
                .lineLimit(1)
                .minimumScaleFactor(0.75)
        }
        .frame(width: size, height: size)
    }

    private func gaugeColor(forRemaining remainingPercent: Int) -> Color {
        switch remainingPercent {
        case ...15: return .red
        case ...40: return .orange
        default: return .blue
        }
    }

    private func toggleLaunchAtLogin() {
        do {
            if launchAtLogin {
                try SMAppService.mainApp.unregister()
            } else {
                try SMAppService.mainApp.register()
            }
            launchAtLogin = SMAppService.mainApp.status == .enabled
            loginItemError = nil
        } catch {
            loginItemError = "로그인 항목 변경 실패: \(error.localizedDescription)"
        }
    }
}
