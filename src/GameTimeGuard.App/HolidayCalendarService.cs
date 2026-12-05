using System.Net.Http;
using System.Text.Json;
using GameTimeGuard.Services;

namespace GameTimeGuard.App;

public sealed class HolidayCalendarService
{
    private const string TimorUrl = "https://timor.tech/api/holiday/year/{0}";
    private const string NagerUrl = "https://date.nager.at/api/v3/PublicHolidays/{0}/CN";
    private readonly ConfigService _config;
    private readonly HttpClient _http;
    private string _status = LanguageService.T("使用本地周末规则");

    public HolidayCalendarService(ConfigService config)
    {
        _config = config;
        var handler = new HttpClientHandler();
        try
        {
            handler.SslProtocols = System.Security.Authentication.SslProtocols.Tls12 |
                                   System.Security.Authentication.SslProtocols.Tls13;
        }
        catch
        {
            // Use the platform default if the runtime lacks TLS 1.3.
        }

        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("GameTimeGuard/0.2.6");
    }

    public string StatusText => _status;

    public async Task RefreshIfNeededAsync()
    {
        var config = _config.Snapshot();
        var year = DateTime.Now.Year;
        var stale = config.CalendarYear != year ||
                    config.CalendarUpdatedUtc == default ||
                    DateTime.UtcNow - config.CalendarUpdatedUtc.ToUniversalTime() > TimeSpan.FromDays(7);
        if (!stale && config.HolidayDates.Count > 0) return;
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        var year = DateTime.Now.Year;
        try
        {
            await RefreshFromTimorAsync(year);
            return;
        }
        catch (Exception ex)
        {
            Log.Warn(LanguageService.T("更新 Timor 节假日失败，尝试备用接口：") + ex.Message);
        }

        try
        {
            await RefreshFromNagerAsync(year);
        }
        catch (Exception ex)
        {
            _status = LanguageService.T("联网更新失败，继续使用本地周末规则");
            Log.Warn(LanguageService.T("更新备用节假日接口失败：") + ex.Message);
        }
    }

    private async Task RefreshFromTimorAsync(int year)
    {
        var json = await _http.GetStringAsync(string.Format(TimorUrl, year));
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("holiday", out var holiday) ||
            holiday.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(LanguageService.T("节假日接口返回格式异常。"));
        }

        var holidays = new List<string>();
        var workdays = new List<string>();
        foreach (var item in holiday.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Object) continue;
            var dateText = item.Value.TryGetProperty("date", out var dateElement)
                ? dateElement.GetString()
                : $"{year}-{item.Name}";
            if (!DateTime.TryParse(dateText, out var date)) continue;
            var dateKey = date.ToString("yyyy-MM-dd");
            var isHoliday = item.Value.TryGetProperty("holiday", out var holidayFlag) &&
                            holidayFlag.ValueKind == JsonValueKind.True;
            if (isHoliday) holidays.Add(dateKey);
            else workdays.Add(dateKey);
        }

        Save(year, holidays, workdays);
        _status = LanguageService.IsEnglishMode
            ? $"Updated {year} holidays: {holidays.Count} days off, {workdays.Count} make-up workdays"
            : $"已更新 {year} 年节假日：休息 {holidays.Count} 天，补班 {workdays.Count} 天";
        Log.Info(_status);
    }

    private async Task RefreshFromNagerAsync(int year)
    {
        var json = await _http.GetStringAsync(string.Format(NagerUrl, year));
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException(LanguageService.T("备用节假日接口返回格式异常。"));
        }

        var holidays = new List<string>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("date", out var dateElement)) continue;
            var dateText = dateElement.GetString();
            if (DateTime.TryParse(dateText, out var date))
            {
                holidays.Add(date.ToString("yyyy-MM-dd"));
            }
        }

        Save(year, holidays, new List<string>());
        _status = LanguageService.IsEnglishMode
            ? $"Updated {year} public holidays: {holidays.Count} days (fallback source, no make-up workdays)"
            : $"已更新 {year} 年公共假日 {holidays.Count} 天（备用源，无补班数据）";
        Log.Info(_status);
    }

    private void Save(int year, List<string> holidays, List<string> workdays)
    {
        _config.Update(config =>
        {
            config.CalendarYear = year;
            config.HolidayDates = holidays.Distinct().OrderBy(d => d).ToList();
            config.WorkdayDates = workdays.Distinct().OrderBy(d => d).ToList();
            config.CalendarUpdatedUtc = DateTime.UtcNow;
        });
    }
}
