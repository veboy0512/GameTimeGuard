using System.Windows;
using GameTimeGuard.Models;
using GameTimeGuard.Services;

namespace GameTimeGuard.App;

public partial class LimitWindow : Window
{
    private readonly Action _openStats;

    public LimitWindow(LimitEventArgs args, bool enforceLimit, Action openStats)
    {
        InitializeComponent();
        _openStats = openStats;

        var weekly = args.Kind == LimitKind.Weekly;
        TitleText.Text = weekly ? LanguageService.T("本周的游戏时间已用完") : LanguageService.T("今天的游戏时间已用完");

        var resetText = weekly
            ? (LanguageService.IsEnglishMode ? $"{args.ResetAt:MMM d HH:mm}" : $"{args.ResetAt:M月d日 HH:mm}")
            : $"{args.ResetAt:HH:mm}";
        if (LanguageService.IsEnglishMode)
        {
            DetailText.Text = enforceLimit
                ? $"{(weekly ? "This week's" : "Today's")} limit is used up. Managed games will be closed and cannot be relaunched."
                : $"{(weekly ? "This week's" : "Today's")} limit is used up. Reminder-only mode is active; games will not be force-closed.";
            StatsText.Text = $"Today {TimeFormat.Friendly(args.TodaySeconds)} · This week {TimeFormat.Friendly(args.WeekSeconds)}";
            ResetText.Text = $"{(weekly ? "Weekly" : "Daily")} limit resets at {resetText}";
        }
        else
        {
            DetailText.Text = enforceLimit
                ? $"{(weekly ? LanguageService.T("本周") : LanguageService.T("今日"))}额度已用完。已纳管的游戏将被关闭，且无法再次启动。"
                : $"{(weekly ? LanguageService.T("本周") : LanguageService.T("今日"))}额度已用完。当前为仅提醒模式，游戏不会被强制关闭。";
            StatsText.Text = $"今日已玩 {TimeFormat.Friendly(args.TodaySeconds)} · 本周已玩 {TimeFormat.Friendly(args.WeekSeconds)}";
            ResetText.Text = weekly
                ? $"将在 {resetText} 重置本周额度"
                : $"将在 {resetText} 重置今日额度";
        }

        Loaded += (_, _) =>
        {
            Activate();
            Topmost = true;
        };
    }

    private void Stats_Click(object sender, RoutedEventArgs e)
    {
        _openStats();
        Close();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
