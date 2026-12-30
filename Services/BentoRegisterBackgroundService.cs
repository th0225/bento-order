using bento_order.Models;

namespace bento_order.Services;

// 每月 26 日 00:30（台灣時間）產生剛結束週期的便當登記表。
// 啟動時與每天 00:30 都檢查一次，還沒產生才產生：26 日剛好停機或失敗時會自動補上。
public class BentoRegisterBackgroundService : BackgroundService
{
    private static readonly TimeSpan RunAt = new(0, 30, 0);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BentoRegisterBackgroundService> _logger;

    public BentoRegisterBackgroundService(IServiceScopeFactory scopeFactory,
        ILogger<BentoRegisterBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 不要拖住網站啟動
        await Task.Yield();

        while (!stoppingToken.IsCancellationRequested)
        {
            await GenerateIfMissingAsync();

            var now = AppTime.Now;
            var next = now.Date + RunAt;
            if (now >= next)
            {
                next = next.AddDays(1);
            }
            await Task.Delay(next - now, stoppingToken);
        }
    }

    private async Task GenerateIfMissingAsync()
    {
        var period = SettlementPeriod.LastClosed(AppTime.Today);
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var register = scope.ServiceProvider
                .GetRequiredService<BentoRegisterService>();

            if (!await register.ExistsAsync(period))
            {
                await register.GenerateAsync(period);
                _logger.LogInformation("已產生便當登記表：{Year} 年 {Month} 月",
                    period.Year, period.Month);
            }
        }
        catch (Exception ex)
        {
            // 隔天會再試一次；/admin/stats 會提示尚未產生
            _logger.LogError(ex, "產生便當登記表失敗：{Year} 年 {Month} 月",
                period.Year, period.Month);
        }
    }
}
