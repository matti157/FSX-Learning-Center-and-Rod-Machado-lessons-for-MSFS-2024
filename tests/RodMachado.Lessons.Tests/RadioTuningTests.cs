using RodMachado.Lessons;

namespace RodMachado.Lessons.Tests;

/// <summary>Step 8: the radios tuned from the Flight analysis map.</summary>
public class RadioTuningTests
{
    private sealed class Sim : ILessonSim
    {
        public double MagVar;
        public List<(LessonCommand Command, double Value)> Commands { get; } = [];
        public double Read(LessonVar v) => v == LessonVar.MagneticVariationDegrees ? MagVar : 0;
        public void Command(LessonCommand command, double value) => Commands.Add((command, value));
        public void PlayClip(string clip) { }
        public void ShowText(string text, int level) { }
        public void Highlight(string gauge, bool on) { }
        public void LessonEnded(int doneFlag) { }
    }

    [Theory]
    [InlineData("nav1|116.80", "nav1", 116.8, null)]
    [InlineData("NAV2|113.4", "nav2", 113.4, null)]
    [InlineData("adf|362", "adf", 362.0, null)]
    [InlineData("nav1|110.90|136.4", "nav1", 110.9, 136.4)]
    public void ValidCommands(string value, string radio, double frequency, double? course)
    {
        var tune = RadioTuning.Parse(value);
        Assert.NotNull(tune);
        Assert.Equal((radio, frequency, course), (tune.Radio, tune.Frequency, tune.CourseTrue));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("com1|121.5")]
    [InlineData("nav1|362")]
    [InlineData("adf|116.8")]
    [InlineData("adf|362|90")]
    [InlineData("nav1|abc")]
    [InlineData("nav1|110.9|400")]
    [InlineData("nav1|110,90")]
    public void InvalidCommandsAreRefused(string? value) => Assert.Null(RadioTuning.Parse(value));

    [Fact]
    public void VorAndNdbSetOnlyTheFrequency()
    {
        var sim = new Sim();
        Assert.Equal("Map: NAV2 116.80 MHz", RadioTuning.Apply(sim, RadioTuning.Parse("nav2|116.8")!));
        Assert.Equal("Map: ADF 362 kHz", RadioTuning.Apply(sim, RadioTuning.Parse("adf|362")!));
        Assert.Equal([(LessonCommand.Nav2Frequency, 116.8), (LessonCommand.AdfFrequency, 362.0)], sim.Commands);
    }

    [Fact]
    public void TheIlsCourseGoesOnTheObsAsMagnetic()
    {
        // Seattle: variation 15° east, localizer 14R of KBFI about 151° true = 136° magnetic
        var sim = new Sim { MagVar = 15.4 };
        Assert.Equal("Map: NAV1 110.90 MHz, course 136", RadioTuning.Apply(sim, RadioTuning.Parse("nav1|110.90|151.4")!));
        Assert.Equal([(LessonCommand.Nav1Frequency, 110.9), (LessonCommand.Nav1Obs, 136.0)], sim.Commands);
        // across north: 005° true with 10° east = 355°
        sim.MagVar = 10;
        sim.Commands.Clear();
        RadioTuning.Apply(sim, RadioTuning.Parse("nav2|109.5|5")!);
        Assert.Equal((LessonCommand.Nav2Obs, 355.0), sim.Commands[1]);
    }
}
