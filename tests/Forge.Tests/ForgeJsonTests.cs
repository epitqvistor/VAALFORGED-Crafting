namespace Forge.Tests;

public class ForgeJsonTests
{
    static readonly FieldView Field = new(0, false, true, false, "Hale", 7, 8, ["+45 to maximum Life"], "40-49");

    static readonly ItemState State = new(12, 3, 2, false, "Storm Shell", "Vaal Regalia", [Field],
        [new CurrencyView(ForgeCurrency.Chaos, 4, [null, "This field is empty."])], null);

    static readonly Dictionary<string, Action> Samples = new()
    {
        [nameof(BenchOpened)] = () => RoundTrip(new BenchOpened(ForgeProtocol.Contract)),
        [nameof(OpenForge)] = () => RoundTrip(new OpenForge(1)),
        [nameof(CloseForge)] = () => RoundTrip(new CloseForge(1)),
        [nameof(SelectItem)] = () => RoundTrip(new SelectItem(1, 12)),
        [nameof(PoolRequest)] = () => RoundTrip(new PoolRequest(1, 3, 0, 1)),
        [nameof(PoolPage)] = () => RoundTrip(new PoolPage(1, 3, 0, 1, 2,
            [new PoolFamily("+# to maximum Life", 0.25, [new PoolTier("Hale", 18, ["+(40-49) to maximum Life"], 0.125)])])),
        [nameof(ForgeRequest)] = () => RoundTrip(new ForgeRequest(1, 2, 12, 3, 0, ForgeCurrency.Vaal)),
        [nameof(ForgeResult)] = () => RoundTrip(new ForgeResult(1, 2, true, "Forged.", State)),
        ["ForgeResult empty altar"] = () => RoundTrip(new ForgeResult(1, 2, false, "It is gone.", null)),
        [nameof(StateMessage)] = () => RoundTrip(new StateMessage(1, State)),
        ["StateMessage empty altar"] = () => RoundTrip(new StateMessage(1, null)),
    };

    public static TheoryData<string> SampleNames => [.. Samples.Keys];

    static void RoundTrip<T>(T message) where T : class
    {
        string json = ForgeJson.Write(message);
        Assert.True(ForgeJson.TryRead(json, out T? read), json);
        Assert.Equal(json, ForgeJson.Write(read));
    }

    /// <summary>LECE writes the client's messages, and an enum as its number. In the game it runs with its own copy of
    /// System.Text.Json, so it does not see a [JsonConverter] of the mod: 1.0.1 relied on one, and no craft was answered.</summary>
    [Fact]
    public void Currency_IsReadAsLeceWritesIt() => Assert.All(Enum.GetValues<ForgeCurrency>(), currency =>
    {
        string number = System.Text.Json.JsonSerializer.Serialize(currency);
        Assert.Equal(((int)currency).ToString(System.Globalization.CultureInfo.InvariantCulture), number);
        Assert.True(ForgeJson.TryRead(Request(number), out ForgeRequest? request), number);
        Assert.Equal(currency, request.Currency);
    });

    /// <summary>The numbers are on the wire: a change needs a new <see cref="ForgeProtocol.Contract"/>.</summary>
    [Fact]
    public void Currency_NumbersAreFixed() => Assert.Equal(
        [("Transmutation", 0), ("Augmentation", 1), ("Regal", 2), ("Exalted", 3), ("Alteration", 4), ("Chaos", 5), ("Conflict", 6),
            ("Divine", 7), ("Annulment", 8), ("Vaal", 9)],
        Enum.GetValues<ForgeCurrency>().Select(c => (c.ToString(), (int)c)));

    /// <summary>In the game LECE sees no attribute of System.Text.Json in this mod, so nothing may depend on one.</summary>
    [Fact]
    public void Messages_HaveNoSerializerAttributes()
    {
        Type[] types = [.. typeof(ForgeProtocol).Assembly.GetTypes().Where(t => t.Namespace == typeof(ForgeProtocol).Namespace && t.IsPublic)];
        Assert.Contains(typeof(ForgeRequest), types);
        var attributes = types.SelectMany(t => t.GetCustomAttributesData().Concat(t.GetMembers().SelectMany(m => m.GetCustomAttributesData()))
            .Concat(t.GetConstructors().SelectMany(c => c.GetParameters()).SelectMany(p => p.GetCustomAttributesData())));
        Assert.DoesNotContain(attributes, a => a.AttributeType.Namespace!.StartsWith("System.Text.Json", StringComparison.Ordinal));
    }

    static string Request(string currency) =>
        $$"""{"session":1,"request":2,"itemId":12,"revision":3,"field":0,"currency":{{currency}}}""";

    [Theory]
    [MemberData(nameof(SampleNames))]
    public void RoundTrip_EveryMessage(string name) => Samples[name]();

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Damaged_ReturnsFalse(string json)
    {
        Assert.False(ForgeJson.TryRead(json, out ForgeRequest? message));
        Assert.Null(message);
    }

    [Theory]
    [InlineData("99")]
    [InlineData("10")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    [InlineData("true")]
    [InlineData("\"5\"")]
    [InlineData("\"\"")]
    [InlineData("\"99\"")]
    [InlineData("\"Mirror\"")]
    [InlineData("\"Augmentation, Regal\"")]
    [InlineData("null")]
    public void Damaged_Currency_ReturnsFalse(string currency) =>
        Assert.False(ForgeJson.TryRead(Request(currency), out ForgeRequest? _));

    [Fact]
    public void Currency_TravelsAsName()
    {
        Assert.True(ForgeJson.TryRead(Request("\"Chaos\""), out ForgeRequest? request));
        Assert.Equal(ForgeCurrency.Chaos, request.Currency);
        Assert.Equal(Request("\"Chaos\""), ForgeJson.Write(request));
    }

    [Fact]
    public void Damaged_NullList_ReturnsFalse() =>
        Assert.False(ForgeJson.TryRead("""{"session":1,"revision":3,"field":0,"page":0,"pages":1,"families":null}""",
            out PoolPage? _));

    [Fact]
    public void Envelope_RoundTrip()
    {
        string json = ForgeJson.Write(new OpenForge(1));
        byte[] frame = NmodEnvelope.Encode(ForgeProtocol.Channel, nameof(OpenForge), json, 1);
        Assert.True(NmodEnvelope.TryDecode(frame, out string channel, out string type, out string payload));
        Assert.Equal((ForgeProtocol.Channel, nameof(OpenForge), json), (channel, type, payload));
    }
}
