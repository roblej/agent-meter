using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgentMeter.App.Infrastructure;

namespace AgentMeter.App.ViewModels;

/// <summary>
/// 통합 팝업(macOS 통합 앱의 MenuContentView)의 화면 상태입니다.
/// 숨기지 않은 에이전트 구역만 순서대로 담습니다.
/// </summary>
internal sealed class PopupViewModel : ObservableObject
{
    private static readonly Lazy<ImageSource> AppIcon = new(() =>
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri("pack://application:,,,/Assets/AgentMeter.png", UriKind.Absolute);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    });

    private int _hiddenCount;

    public ObservableCollection<ProviderViewModel> Providers { get; } = [];

    public ImageSource Icon => AppIcon.Value;

    public string Subtitle => Providers.Any(provider => provider.IsLoading) ? "사용량 업데이트 중" : "에이전트 사용량 한눈에 보기";

    public bool CanRefreshAll => !Providers.Any(provider => provider.IsLoading);

    /// <summary>"숨기기 (2)" 처럼 숨긴 에이전트 수를 붙입니다.</summary>
    public string HideButtonText => _hiddenCount > 0 ? $"숨기기 ({_hiddenCount})" : "숨기기";

    /// <summary>보이는 구역 목록과 숨긴 수를 바꿉니다(순서 유지, 첫 구역 외에는 구분선).</summary>
    public void SetProviders(IReadOnlyList<ProviderViewModel> providers, int hiddenCount)
    {
        if (!Providers.SequenceEqual(providers))
        {
            Providers.Clear();
            foreach (var provider in providers)
            {
                Providers.Add(provider);
            }
        }
        for (var index = 0; index < Providers.Count; index++)
        {
            Providers[index].ShowDivider = index > 0;
        }
        _hiddenCount = hiddenCount;
        RaiseAllChanged();
    }

    /// <summary>구역 상태가 바뀌었을 때 머리글·새로고침 버튼을 갱신합니다.</summary>
    public void Refresh() => RaiseAllChanged();
}
