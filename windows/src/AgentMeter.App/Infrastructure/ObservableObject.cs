using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AgentMeter.App.Infrastructure;

internal abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>모든 바인딩을 한 번에 새로 고칩니다.</summary>
    protected void RaiseAllChanged() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    protected void RaiseChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
