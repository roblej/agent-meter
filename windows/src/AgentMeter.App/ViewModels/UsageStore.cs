using AgentMeter.App.Infrastructure;
using AgentMeter.Core;
using AgentMeter.Core.Display;

namespace AgentMeter.App.ViewModels;

/// <summary>
/// 에이전트 하나의 최근 조회 결과와 진행 상태를 보관합니다(macOS 의 UsageStore 와 같은 역할).
/// 조회에 실패해도 마지막으로 성공한 값은 유지하고 오류 메시지만 바꿉니다.
/// </summary>
internal sealed class UsageStore(IUsageProvider provider)
{
    public IUsageProvider Provider { get; } = provider;

    public MeterView? Snapshot { get; private set; }

    public bool IsLoading { get; private set; }

    public string? ErrorMessage { get; private set; }

    public DateTimeOffset? LastUpdated { get; private set; }

    /// <summary>UI 스레드에서 발생합니다.</summary>
    public event EventHandler? Changed;

    public async Task RefreshAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        ErrorMessage = null;
        Changed?.Invoke(this, EventArgs.Empty);

        try
        {
            var current = Provider;
            Snapshot = await Task.Run(() => current.FetchAsync());
            LastUpdated = DateTimeOffset.Now;
        }
        catch (UsageException exception)
        {
            ErrorMessage = exception.Message;
            Log.Info($"{Provider.Name} 조회 실패 ({exception.Kind}): {exception.Message}");
        }
        catch (Exception exception)
        {
            ErrorMessage = $"{Provider.Name} 사용량 조회 중 예기치 못한 오류가 발생했습니다: {exception.Message}";
            Log.Error($"{Provider.Name} 조회 중 예외", exception);
        }
        finally
        {
            IsLoading = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
