using NewAI_CV_builder.Utilities;

namespace NewAI_CV_builder.Tests;

public class JsbBridgeSettingsTests
{
    private const string ValidToken = "0123456789abcdef0123";

    private static Func<string, string?> Variables(params (string Name, string? Value)[] values)
    {
        var map = values.ToDictionary(v => v.Name, v => v.Value);
        return name => map.TryGetValue(name, out var value) ? value : null;
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("false")]
    [TestCase("0")]
    public void Load_WhenNotEnabled_ReturnsNoSettingsAndNoProblem(string? enabled)
    {
        //Act
        var result = JsbBridgeSettings.Load(Variables(("JSB_BRIDGE_ENABLED", enabled), ("JSB_BRIDGE_TOKEN", ValidToken)));

        //Assert
        Assert.That(result.Settings, Is.Null);
        Assert.That(result.Problem, Is.Null);
    }

    [TestCase("true")]
    [TestCase(" TRUE ")]
    [TestCase("1")]
    [TestCase("yes")]
    public void Load_WhenEnabledWithToken_UsesDefaultPort(string enabled)
    {
        //Act
        var result = JsbBridgeSettings.Load(Variables(("JSB_BRIDGE_ENABLED", enabled), ("JSB_BRIDGE_TOKEN", ValidToken)));

        //Assert
        Assert.That(result.Problem, Is.Null);
        Assert.That(result.Settings, Is.EqualTo(new JsbBridgeSettings(JsbBridgeSettings.DefaultPort, ValidToken)));
    }

    [Test]
    public void Load_WhenPortIsSet_UsesIt()
    {
        //Act
        var result = JsbBridgeSettings.Load(Variables(
            ("JSB_BRIDGE_ENABLED", "true"), ("JSB_BRIDGE_PORT", " 6001 "), ("JSB_BRIDGE_TOKEN", ValidToken)));

        //Assert
        Assert.That(result.Settings?.Port, Is.EqualTo(6001));
    }

    [TestCase("abc")]
    [TestCase("80")]
    [TestCase("70000")]
    public void Load_WhenPortIsInvalid_ReturnsProblem(string port)
    {
        //Act
        var result = JsbBridgeSettings.Load(Variables(
            ("JSB_BRIDGE_ENABLED", "true"), ("JSB_BRIDGE_PORT", port), ("JSB_BRIDGE_TOKEN", ValidToken)));

        //Assert
        Assert.That(result.Settings, Is.Null);
        Assert.That(result.Problem, Does.Contain("JSB_BRIDGE_PORT"));
    }

    [TestCase(null)]
    [TestCase("short")]
    public void Load_WhenTokenIsMissingOrShort_ReturnsProblem(string? token)
    {
        //Act
        var result = JsbBridgeSettings.Load(Variables(("JSB_BRIDGE_ENABLED", "true"), ("JSB_BRIDGE_TOKEN", token)));

        //Assert
        Assert.That(result.Settings, Is.Null);
        Assert.That(result.Problem, Does.Contain("JSB_BRIDGE_TOKEN"));
    }

    [Test]
    public void ToString_DoesNotRevealToken()
    {
        //Act
        var text = new JsbBridgeSettings(5187, ValidToken).ToString();

        //Assert
        Assert.That(text, Does.Not.Contain(ValidToken));
    }
}
