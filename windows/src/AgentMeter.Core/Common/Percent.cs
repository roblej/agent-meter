namespace AgentMeter.Core.Common;

internal static class Percent
{
    /// <summary>0~100 사용률을 반올림(0.5 는 올림, Swift rounded() 와 같음)한 정수 퍼센트로 바꿉니다.</summary>
    public static int FromUtilization(double utilization) =>
        (int)Math.Round(Math.Clamp(utilization, 0, 100), MidpointRounding.AwayFromZero);

    /// <summary>0~1 남은 비율을 반올림한 정수 퍼센트로 바꿉니다.</summary>
    public static int FromFraction(double fraction) =>
        (int)Math.Round(Math.Clamp(fraction, 0, 1) * 100, MidpointRounding.AwayFromZero);
}
