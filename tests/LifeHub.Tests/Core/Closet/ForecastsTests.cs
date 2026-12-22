using LifeHub.Core.Closet;

namespace LifeHub.Tests.Core.Closet;

public sealed class ForecastsTests
{
    [Theory]
    [InlineData("40.04999, -100.0512", "40,-100.1")]
    [InlineData("(40.123456, -99.987654)", "40.1,-100")]
    [InlineData("40.12° N, 99.98° W", "40.1,-100")]
    [InlineData("40.12 -99.98", "40.1,-100")]
    [InlineData("0, 0", "0,0")]
    public void An_area_is_rounded_the_moment_its_typed(string typed, string kept)
    {
        Assert.Equal(kept, ForecastArea.Parse(typed)?.ToString());
        Assert.Equal(ForecastArea.Parse(typed), ForecastArea.Parse(kept));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Springfield")]
    [InlineData("40.1")]
    [InlineData("91, 10")]
    [InlineData("40.1, -181")]
    [InlineData("40.1, -100/../../x")]
    public void Anything_else_isnt_an_area(string? typed) => Assert.Null(ForecastArea.Parse(typed));

    [Fact]
    public void A_day_is_its_waking_hours()
    {
        var day = new DateOnly(2026, 12, 22);
        ForecastHour At(int hour, double f, int? rain = 0) => new(day.ToDateTime(new TimeOnly(hour, 0)), f, rain);
        var forecast = Forecasts.ForDay([At(3, 10, 90), At(8, 41.4), At(15, 52.6), At(20, 45, null), At(22, 30, 90), new(day.AddDays(1).ToDateTime(new TimeOnly(9, 0)), 90, 0)], day);
        Assert.Equal(new DayForecast(41, 53, false), forecast);
        Assert.Equal(WeatherBand.Cool, forecast!.Band);
        Assert.Equal("41° to 53°", forecast.Text);
        Assert.Null(Forecasts.ForDay([At(3, 10)], day));
    }

    [Theory]
    [InlineData(80, WeatherBand.Hot)]
    [InlineData(79.5, WeatherBand.Warm)]
    [InlineData(55, WeatherBand.Mild)]
    [InlineData(40, WeatherBand.Cool)]
    [InlineData(-5, WeatherBand.Cold)]
    public void Temperatures_fall_into_bands(double f, WeatherBand band) => Assert.Equal(band, WearDays.ForTemperature(f));
}
