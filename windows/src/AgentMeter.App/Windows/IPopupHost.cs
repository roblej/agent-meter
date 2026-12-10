using AgentMeter.Core;

namespace AgentMeter.App.Windows;

/// <summary>통합 팝업의 버튼·메뉴가 앱 전체 동작을 요청할 때 쓰는 통로입니다.</summary>
internal interface IPopupHost
{
    void Refresh(ProviderId id);

    /// <summary>숨기지 않은 에이전트를 모두 다시 조회합니다.</summary>
    void RefreshVisible();

    bool IsStartupEnabled { get; }

    void SetStartupEnabled(bool enabled);

    bool IsTaskbarDisplayEnabled { get; }

    void SetTaskbarDisplayEnabled(bool enabled);

    /// <summary>절반 넘게 쓴 한도가 다시 차면 Windows 알림을 보내는지.</summary>
    bool IsRefillNotificationEnabled { get; }

    void SetRefillNotificationEnabled(bool enabled);

    IReadOnlyList<ProviderToggle> ProviderToggles { get; }

    /// <summary>enabled=false 면 숨깁니다(최소 1개는 표시).</summary>
    void SetProviderEnabled(ProviderId id, bool enabled);

    /// <summary>"에이전트 연결" 메뉴 항목 글자. 예: "Codex: 설치 후 로그인…"</summary>
    string SetupMenuText(ProviderId id);

    /// <summary>공식 CLI 의 설치·로그인을 터미널 창에서 시작합니다.</summary>
    void RunSetup(ProviderId id);

    void Exit();
}

/// <param name="Enabled">표시 중이면 true(숨기지 않음).</param>
/// <param name="CanToggle">설치된 것 중 마지막으로 표시 중인 하나는 숨길 수 없게 합니다.</param>
/// <param name="Available">이 PC 에 CLI 나 로그인 정보가 있는지.</param>
internal sealed record ProviderToggle(ProviderId Id, string Name, bool Enabled, bool CanToggle, bool Available);
