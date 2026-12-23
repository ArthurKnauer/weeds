using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the sun position from time of day, month and latitude; marked [Test], run by TestRunner.
public partial class TestRunner
{
    private static float Elevation(Vector3 sun) => Mathf.RadToDeg(Mathf.Asin(sun.Y));

    [Test("Sun position: month 0 is January 1st, 12 December 24th")]
    private static void SunMonthToDay()
    {
        Check(Mathf.IsEqualApprox(SolarPosition.DayOfYear(0f), 0f), "month 0 is day 0 (January 1st)");
        Check(Mathf.IsEqualApprox(SolarPosition.DayOfYear(12f), 357f), "month 12 is day 357 (December 24th)");
    }

    [Test("Sun position: noon elevation by season and latitude")]
    private static void SunNoonElevation()
    {
        // Declination about +23.4 deg near the June solstice (day ~171, month ~5.75).
        float june = SolarPosition.MonthOfDay(171f);
        float noon52 = Elevation(SolarPosition.Direction(12f, june, 52f));
        Check(Mathf.Abs(noon52 - (90f - 52f + 23.44f)) < 0.5f, $"52 N June noon: expected ~61.4 deg, got {noon52}");
        float noonSouth = Elevation(SolarPosition.Direction(12f, june, -52f));
        Check(Mathf.Abs(noonSouth - (90f - 52f - 23.44f)) < 0.5f, $"52 S June noon: expected ~14.6 deg, got {noonSouth}");
        // Near the March equinox (day ~79): 90 - latitude at noon, and up at 6 h.
        float march = SolarPosition.MonthOfDay(79f);
        float equinox = Elevation(SolarPosition.Direction(12f, march, 52f));
        Check(Mathf.Abs(equinox - 38f) < 1f, $"52 N equinox noon: expected ~38 deg, got {equinox}");
        Check(Mathf.Abs(Elevation(SolarPosition.Direction(6f, march, 52f))) < 1f, "equinox sunrise near 6 h");
    }

    [Test("Sun position: rises east, sets west, noon south in the north and north in the south")]
    private static void SunCompass()
    {
        // North is -Z, east +X.
        Vector3 morning = SolarPosition.Direction(8f, 6f, 52f);
        Vector3 evening = SolarPosition.Direction(16f, 6f, 52f);
        Check(morning.X > 0f && evening.X < 0f, $"morning east, evening west: {morning}, {evening}");
        Check(SolarPosition.Direction(12f, 6f, 52f).Z > 0f, "52 N: the noon sun is south (+Z)");
        Check(SolarPosition.Direction(12f, 6f, -52f).Z < 0f, "52 S: the noon sun is north (-Z)");
        Check(Mathf.IsEqualApprox(SolarPosition.Direction(9.3f, 3.1f, 47f).Length(), 1f), "unit vector");
        Check(SolarPosition.Direction(0f, 6f, 52f).Y < 0f, "midnight: below the horizon");
    }

    [Test("Day length slider: logarithmic, 0.1 min to 24 h, round trips, stop at the low end, readable texts")]
    private static void DayLengthSlider()
    {
        Check(DayClock.MaxDayMinutes == 1440f && DayClock.MinDayMinutes == 0.1f, "0.1 min to 24 h");
        Check(DayClock.FromTravel(1.0) == DayClock.MaxDayMinutes && DayClock.Travel(DayClock.MaxDayMinutes) == 1.0, "the high end");
        Check(DayClock.FromTravel(0.0) == 0.0 && DayClock.Travel(0.0) == 0.0, "the low end stops the day");
        Check(DayClock.FromTravel(DayClock.StopTravel * 0.9) == 0.0, "a clear stretch of the low end stops it");
        Check(DayClock.Travel(DayClock.MinDayMinutes) == DayClock.StopTravel && (float)DayClock.FromTravel(DayClock.StopTravel) == DayClock.MinDayMinutes, "the shortest day beside the stop");
        Check(DayClock.Travel(0.05) == DayClock.StopTravel && DayClock.Travel(5000.0) == 1.0, "what lies beyond shows at the ends");
        // Logarithmic: every doubling takes the same way.
        double doubling = DayClock.Travel(2.0) - DayClock.Travel(1.0);
        Check(Mathf.IsEqualApprox(DayClock.Travel(1440.0) - DayClock.Travel(720.0), doubling), "every doubling takes the same travel");
        double last = -1.0;
        for (int i = 0; i <= 1000; i++)
        {
            double minutes = DayClock.FromTravel(i / 1000.0);
            Check(minutes >= last, $"longer to the right: {last} -> {minutes} at {i / 1000.0}");
            // The slider snaps to thousandths: a length it gave must come back as itself.
            double snapped = Mathf.Snapped(DayClock.Travel(minutes), 0.001);
            Check(DayClock.FromTravel(snapped) == minutes, $"{minutes} min comes back as {DayClock.FromTravel(snapped)}");
            last = minutes;
        }
        foreach (var (minutes, text) in new[] { (0.0, "stop"), (DayClock.MinDayMinutes, "0.1 min"), (0.5, "0.5 min"), (1.9, "1.9 min"), (4.0, "4 min"), (59.0, "59 min"), (60.0, "1 h"), (125.0, "2 h 05 min"), (1440.0, "24 h") })
            Check(DayClock.LengthText(minutes) == text, $"{minutes} min reads '{DayClock.LengthText(minutes)}', not '{text}'");
        // Real time at a high frame rate: a frame is less than a step of a float at 18 h.
        double hours = 18.0;
        for (int i = 0; i < 300 * 60; i++)
            hours = DayClock.Advance(hours, 1.0 / 300.0, DayClock.MaxDayMinutes);
        Check(Mathf.Abs(hours - 18.0 - 1.0 / 60.0) < 1e-6, $"a minute of a 24 h day is a minute: {(hours - 18.0) * 60.0}");
    }

    [Test("Esc menu: no slider moves or resizes with its value; the time follows the day except while dragged; a saved length stays")]
    private async Task MenuSlidersKeepTheirPlace()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var settings = main.GetNode<SceneSettings>("SceneSettings");
            var menu = main.GetNode<SettingsMenu>("Hud/SettingsMenu");
            menu.PauseOnFocusLoss = false;
            settings.DayLength = 47.3f; // between the slider's steps, as an old file or a typed value can have it
            menu.Open();
            await NextFrame();
            Check(settings.DayLength == 47.3f, $"opening the menu leaves the day length: {settings.DayLength}");
            settings.DayLength = 0f;
            HSlider Slider(string label) => menu.FindChildren("*", "Label", true, false).OfType<Label>().First(l => l.Text == label).GetParent().GetChildren().OfType<HSlider>().First();
            foreach (var tab in new[] { new[] { "Time of day", "Day length", "Wind", "Cloud coverage" }, new[] { "Volume", "Mouse sensitivity" } })
            {
                var container = menu.FindChildren("*", "TabContainer", true, false).OfType<TabContainer>().First();
                HSlider first = Slider(tab[0]);
                container.CurrentTab = first.GetParent().GetParent().GetIndex();
                await NextFrame();
                await NextFrame();
                Rect2 column = first.GetGlobalRect();
                foreach (string label in tab)
                {
                    HSlider slider = Slider(label);
                    double before = slider.Value;
                    for (int i = 0; i <= 40; i++)
                    {
                        slider.Value = Mathf.Lerp(slider.MinValue, slider.MaxValue, i / 40.0);
                        await NextFrame();
                        Rect2 now = slider.GetGlobalRect();
                        Check(now.Position.X == column.Position.X && now.Size.X == column.Size.X, $"'{label}' at {slider.Value} moved the slider: {column} -> {now}");
                    }
                    slider.Value = before;
                }
            }
            Slider("Day length").Value = 0.03;
            Check(settings.DayLength == 0f && Slider("Day length").Value == 0.0, "near the low end the day stops, and the grabber goes to the end");

            HSlider time = Slider("Time of day");
            settings.DayLength = 1f;
            float start = settings.SunHours;
            for (int i = 0; i < 10; i++)
                await NextFrame();
            Check(settings.SunHours != start && Mathf.Abs(time.Value - settings.SunHours) < 0.2, $"the slider {time.Value} follows the running day {settings.SunHours}");
            time.EmitSignal(Slider_DragStarted);
            time.Value = 7.0;
            for (int i = 0; i < 10; i++)
                await NextFrame();
            Check(settings.SunHours == 7f && time.Value == 7.0, $"dragged to 7 h with the day running: {settings.SunHours}, slider {time.Value}");
            time.EmitSignal(Slider_DragEnded, true);
            for (int i = 0; i < 10; i++)
                await NextFrame();
            Check(settings.SunHours > 7f, "let go, the day runs on");
            menu.Close();
            settings.DayLength = 0f;

            // The same in the tuning panel (F7).
            var panel = main.GetNode<GameTuningPanel>("Hud/TuningPanel");
            panel.SetOpen(true, "Sky");
            await NextFrame();
            foreach (string path in new[] { "SceneSettings:SunHours", "SceneSettings:DayLength", "SceneSettings:MoonAge", "SceneSettings:NightBrightness" })
            {
                Label? label = panel.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.TooltipText.EndsWith(path));
                Check(label != null, $"no row for {path} on the Sky tab");
                HSlider slider = label!.GetParent().GetChildren().OfType<HSlider>().First();
                float width = slider.Size.X;
                Check(slider.IsVisibleInTree() && width > 20f, $"{path}: the row shows");
                for (int i = 0; i <= 40; i++)
                {
                    slider.Value = Mathf.Lerp(slider.MinValue, slider.MaxValue, i / 40.0);
                    await NextFrame();
                    Check(slider.Size.X == width, $"F7 {path} at {slider.Value} resized the slider: {width} -> {slider.Size.X}");
                }
            }
            Check(settings.DayLength == DayClock.MaxDayMinutes, $"the F7 row reaches 24 h: {settings.DayLength}");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    private static readonly StringName Slider_DragStarted = Slider.SignalName.DragStarted, Slider_DragEnded = Slider.SignalName.DragEnded;

    [Test("Day clock: the day length sets the pace, 0 stops it, midnight wraps without a jump")]
    private static void DayClockAdvance()
    {
        Check(DayClock.Advance(18.5f, 1.0, 0f) == 18.5f, "day length 0: stopped");
        Check(DayClock.Advance(18.5f, 0.0, 10f) == 18.5f, "no step (Shift+T): stopped");
        // A 24-minute day: one real minute is one hour.
        Check(Mathf.IsEqualApprox(DayClock.Advance(6.0, 60.0, 24f), 7.0), "24 min day: 60 s is 1 h");
        Check(Mathf.IsEqualApprox(DayClock.Advance(23.5, 60.0, 24f), 0.5), "wraps past midnight");
        // Many small steps add up like one big one (no drift from float rounding over a day).
        double h = 12.0;
        for (int i = 0; i < 60 * 60; i++)
            h = DayClock.Advance(h, 1.0 / 60.0, 1f); // 60 s of frames, a 1-minute day: one full turn
        Check(Mathf.Abs(h - 12.0) < 0.01, $"a full day returns to noon, got {h}");
        // Midnight is seamless: sun, moon and stars at 24 h equal those at 0 h.
        Check(SolarPosition.Direction(23.9999f, 6f, 52f).DistanceTo(SolarPosition.Direction(0f, 6f, 52f)) < 1e-3f, "sun continuous at midnight");
        Check(SkyEphemeris.MoonDirection(23.9999f, 6f, 52f, 10f).DistanceTo(SkyEphemeris.MoonDirection(0f, 6f, 52f, 10f)) < 1e-3f, "moon continuous at midnight");
        Basis a = SkyEphemeris.EquatorialToScene(23.9999f, 6f, 52f), b = SkyEphemeris.EquatorialToScene(0f, 6f, 52f);
        Check((a.X - b.X).Length() + (a.Y - b.Y).Length() + (a.Z - b.Z).Length() < 1e-3f, "stars continuous at midnight");
    }

    [Test("Sun/moon light: the switch at dusk happens where the light is dark (no pop)")]
    private static void SunMoonSwitchContinuous()
    {
        float moonOverSun = SkyEphemeris.MoonOverSun(SkyEphemeris.PhaseAngleDeg(SkyEphemeris.FullMoonAge));
        (Vector3 Dir, Color Color, float Energy) At(float h) => SceneSettings.SunOrMoonLight(SolarPosition.Direction(h, 6f, 52f),
            SkyEphemeris.MoonDirection(h, 6f, 52f, SkyEphemeris.FullMoonAge), moonOverSun, AtmosphereLook.Default);
        int switches = 0;
        var prev = At(19f);
        for (float h = 19.0005f; h < 23f; h += 0.0005f) // steps of 1.8 s of sun time (a frame of a 2-minute day is 12 s)
        {
            var next = At(h);
            if (next.Dir.DistanceTo(prev.Dir) > 0.1f)
            {
                switches++;
                // Either side dark next to the light at sunset (19 h).
                float sunset = At(19f).Energy;
                Check(prev.Energy < 1e-3f * sunset && next.Energy < 1e-3f * sunset,
                    $"switch at {h:0.000} h with energy {prev.Energy} → {next.Energy}");
            }
            prev = next;
        }
        Check(switches == 1, $"one sun→moon switch at dusk, got {switches}");
    }

    [Test("Sky radiance: real time only while a fast day runs")]
    private static void RealtimeSkyForDayLength()
    {
        Check(!SceneSettings.RealtimeSkyFor(0f), "stopped day: as authored");
        Check(SceneSettings.RealtimeSkyFor(2f), "2-minute day: real time");
        Check(!SceneSettings.RealtimeSkyFor(SceneSettings.RealtimeSkyBelowMinutes), "slow day: as authored");
    }

}
