using System.Net;
using Microsoft.Extensions.Configuration;

public class HubTests
{
    [Theory]
    [InlineData("Who is the admin?",true)]
    [InlineData("Who is the Arm.AI Hub administrator?",true)]
    [InlineData("кто админ",true)]
    [InlineData("Кто администратор проекта?",true)]
    [InlineData("Who is the administrator at Cedar Bank?",false)]
    [InlineData("How to grant admin rights?",false)]
    public void AdministratorQuestions(string question,bool matches) =>
        Assert.Equal(matches,Orchestrator.AdministratorQuestion(question));

    [Theory]
    [InlineData("192.0.2.10",false)]
    [InlineData("::ffff:192.0.2.10",false)]
    [InlineData("127.0.0.1",false)]
    [InlineData("192.0.2.11",true)]
    [InlineData("2001:db8::2",true)]
    public void OwnerExclusion(string ip,bool expected) =>
        Assert.Equal(expected,GuestDemo.ShouldNotify(IPAddress.Parse(ip),"192.0.2.10"));

    [Fact]
    public void GuestCodesAreSingleUse()
    {
        var tickets = new GuestTickets();
        var code = tickets.Issue();
        Assert.False(tickets.Redeem(null));
        Assert.False(tickets.Redeem(new string('A',64)));
        Assert.True(tickets.Redeem(code));
        Assert.False(tickets.Redeem(code));
    }

    [Fact]
    public void MissingSettingsFailClosed()
    {
        Assert.False(GuestDemo.ShouldNotify(IPAddress.Parse("192.0.2.5"),""));
        Assert.False(GuestDemo.ShouldNotify(null,"192.0.2.5"));
        Assert.False(Orchestrator.CanDebug(null));
        Assert.False(Orchestrator.CanDebug("true"));
        Assert.False(Orchestrator.CanDebug(false));
        Assert.True(Orchestrator.CanDebug(true));
    }

    [Fact]
    public void LoginNoticeUsesTrustedLocationAndDubaiTime()
    {
        var headers = new Microsoft.AspNetCore.Http.HeaderDictionary {
            ["X-Arm-Country-en"]="Brazil", ["X-Arm-City"]="S%C3%A3o%20Paulo", ["X-Arm-Network"]="Example%20Telecom",
            ["User-Agent"]="Mozilla/5.0 (Windows NT 10.0) Chrome/130 Edg/130 private-detail"
        };
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var notice = LoginNotice.Format(IPAddress.Parse("::ffff:192.0.2.8"),headers,settings,
            new DateTimeOffset(2026,12,31,22,30,0,TimeSpan.Zero));
        Assert.Contains("192.0.2.8",notice);
        Assert.Contains("Brazil, São Paulo",notice);
        Assert.Contains("Example Telecom",notice);
        Assert.Contains("Edge (Windows)",notice);
        Assert.Contains("2027-01-01 02:30:00",notice);
        Assert.DoesNotContain("private-detail",notice);
        settings["Format"] = "{0}|{1}|{2}|{3}";
        settings["CityNames"] = "São Paulo=SP";
        settings["Locale"] = "ru";
        Assert.Equal("192.0.2.8|SP|Example Telecom|Edge (Windows)",
            LoginNotice.Format(IPAddress.Parse("192.0.2.8"),headers,settings,DateTimeOffset.UtcNow));
    }

    [Fact]
    public void MissingOrInvalidNetworkDetailsStillProduceANotice()
    {
        var headers = new Microsoft.AspNetCore.Http.HeaderDictionary {
            ["X-Arm-City"]="bad%0Avalue", ["X-Forwarded-For"]="spoofed", ["User-Agent"]="secret"
        };
        var notice = LoginNotice.Format(IPAddress.Parse("2001:db8::7"),headers,
            new ConfigurationBuilder().Build(),DateTimeOffset.UtcNow);
        Assert.Contains("Source IP: 2001:db8::7",notice);
        Assert.Contains("Approximate location: —",notice);
        Assert.Contains("Network provider: —",notice);
        Assert.DoesNotContain("spoofed",notice);
        Assert.DoesNotContain("secret",notice);
    }

    [Fact]
    public async Task TelegramPayloadContainsNoChatContent()
    {
        using var handler = new Capture();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://example.invalid/") };
        await GuestDemo.Send(client,"123456:fake-token","123","Login: guest");
        Assert.Equal("/bot123456:fake-token/sendMessage",handler.Path);
        using var json = System.Text.Json.JsonDocument.Parse(handler.Body);
        Assert.Equal(2,json.RootElement.EnumerateObject().Count());
        Assert.Equal("123",json.RootElement.GetProperty("chat_id").GetString());
        Assert.Equal("Login: guest",json.RootElement.GetProperty("text").GetString());
    }

    sealed class Capture : HttpMessageHandler
    {
        public string Path = "", Body = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Path = request.RequestUri!.AbsolutePath;
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Theory]
    [InlineData("Who is Vasya Pupkin?",null,"people")]
    [InlineData("ArMoney Bank projects?",null,"bank-zpb")]
    [InlineData("Projects at ArMoney Bank and who is their manager?",null,"bank-zpb,people")]
    [InlineData("Who is Vasya Pupkin?","hr","hr")]
    [InlineData("Vacation?",null,"hr")]
    [InlineData("Unknown?",null,"")]
    public async Task Routes(string question,string? selected,string ids)
    {
        var config = new ConfigurationBuilder().Build();
        var service = new Orchestrator(config,null!,null!);
        Topic[] catalog = [new("people","People","","","",""), new("bank-zpb","ArMoney Bank","","armoney","",""),
            new("hr","HR","","vacation","","")];
        var steps = await service.Plan(catalog,question,selected,CancellationToken.None);
        Assert.Equal(ids,string.Join(",",steps.Select(x => x.Id)));
        Assert.All(steps,step => Assert.NotEmpty(step.Reason));
    }
}
