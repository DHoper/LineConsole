using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LineConsole.Tests.Saas;

/// <summary>
/// M6 帳號安全：Email 驗證、密碼錯太多次鎖定、忘記密碼、改密碼／登出所有裝置讓舊登入失效、
/// 瀏覽器用 httpOnly Cookie 登入＋CSRF 防護。這個測試主機像正式環境一樣要求驗證 Email。
/// </summary>
public sealed class AuthFlowTests(AuthFlowTests.App app) : IClassFixture<AuthFlowTests.App>
{
    public sealed class App : SaasTestApp
    {
        protected override void Configure(IWebHostBuilder builder) =>
            builder.UseSetting("LineConsole:Auth:RequireConfirmedEmail", "true");
    }

    private readonly Api _anon = new(app.CreateApiClient());
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<string> RegisterConfirmedAsync(string email, string password = "Passw0rd")
    {
        await _anon.OkAsync(_anon.PostAsync("/api/auth/register", new { email, password, displayName = "測試" }));
        var q = SaasTestApp.Query(app.LatestLink(email, "verify-email"));
        await _anon.OkAsync(_anon.PostAsync("/api/auth/confirm-email", new { userId = q["userId"], token = q["token"] }));
        return email;
    }

    [Fact]
    public async Task 註冊後要先驗證Email才能登入()
    {
        var email = Api.NewEmail("verify");
        var reg = await _anon.OkAsync(_anon.PostAsync("/api/auth/register", new { email, password = "Passw0rd", displayName = "新人" }));
        Assert.True(reg.GetProperty("emailConfirmationRequired").GetBoolean());

        var (status, body) = await _anon.PostAsync("/api/auth/login", new { email, password = "Passw0rd" });
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Equal("EMAIL_NOT_CONFIRMED", body.GetProperty("error").GetProperty("code").GetString());

        // 密碼錯的時候不透露「還沒驗證」（不讓人試出誰註冊過）
        (status, body) = await _anon.PostAsync("/api/auth/login", new { email, password = "Wrong123" });
        Assert.Equal("LOGIN_FAILED", body.GetProperty("error").GetProperty("code").GetString());

        // 重寄驗證信，用信裡的連結驗證
        await _anon.OkAsync(_anon.PostAsync("/api/auth/resend-confirmation", new { email }));
        Assert.Equal(2, app.Outbox.List(email).Count);
        var q = SaasTestApp.Query(app.LatestLink(email, "verify-email"));

        (status, _) = await _anon.PostAsync("/api/auth/confirm-email", new { userId = q["userId"], token = "bad-token" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        await _anon.OkAsync(_anon.PostAsync("/api/auth/confirm-email", new { userId = q["userId"], token = q["token"] }));

        var user = await _anon.LoginAsync(email);
        Assert.True((await user.OkAsync(user.GetAsync("/api/auth/me"))).GetProperty("emailConfirmed").GetBoolean());
    }

    [Fact]
    public async Task 不存在的Email_忘記密碼和重寄驗證信也回成功_但不寄信()
    {
        var email = Api.NewEmail("nobody");
        await _anon.OkAsync(_anon.PostAsync("/api/auth/forgot-password", new { email }));
        await _anon.OkAsync(_anon.PostAsync("/api/auth/resend-confirmation", new { email }));
        Assert.Empty(app.Outbox.List(email));

        // 登入失敗的訊息跟密碼錯一樣
        var (_, body) = await _anon.PostAsync("/api/auth/login", new { email, password = "Passw0rd" });
        Assert.Equal("LOGIN_FAILED", body.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task 密碼錯5次就鎖住_重設密碼可以解鎖()
    {
        var email = await RegisterConfirmedAsync(Api.NewEmail("lock"));
        for (var i = 0; i < 4; i++)
            Assert.Equal("LOGIN_FAILED", (await _anon.PostAsync("/api/auth/login", new { email, password = "Wrong123" })).Body.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("ACCOUNT_LOCKED", (await _anon.PostAsync("/api/auth/login", new { email, password = "Wrong123" })).Body.GetProperty("error").GetProperty("code").GetString());

        // 鎖住時密碼對也進不去
        Assert.Equal("ACCOUNT_LOCKED", (await _anon.PostAsync("/api/auth/login", new { email, password = "Passw0rd" })).Body.GetProperty("error").GetProperty("code").GetString());

        await _anon.OkAsync(_anon.PostAsync("/api/auth/forgot-password", new { email }));
        var q = SaasTestApp.Query(app.LatestLink(email, "reset-password"));
        await _anon.OkAsync(_anon.PostAsync("/api/auth/reset-password", new { userId = q["userId"], token = q["token"], newPassword = "NewPassw0rd" }));
        await _anon.LoginAsync(email, "NewPassw0rd");
    }

    [Fact]
    public async Task 重設密碼後_舊的登入全部失效_連結也只能用一次()
    {
        var email = await RegisterConfirmedAsync(Api.NewEmail("reset"));
        var oldSession = await _anon.LoginAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await oldSession.GetAsync("/api/auth/me")).Status);

        await _anon.OkAsync(_anon.PostAsync("/api/auth/forgot-password", new { email }));
        var q = SaasTestApp.Query(app.LatestLink(email, "reset-password"));

        // 太短的密碼：中文錯誤訊息
        var (status, body) = await _anon.PostAsync("/api/auth/reset-password", new { userId = q["userId"], token = q["token"], newPassword = "abc1" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("至少要 8 個字元", body.GetProperty("error").GetProperty("message").GetString());

        await _anon.OkAsync(_anon.PostAsync("/api/auth/reset-password", new { userId = q["userId"], token = q["token"], newPassword = "Brand0New" }));
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldSession.GetAsync("/api/auth/me")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anon.PostAsync("/api/auth/login", new { email, password = "Passw0rd" })).Status);
        await _anon.LoginAsync(email, "Brand0New");

        // 同一個連結再用一次：無效
        (status, _) = await _anon.PostAsync("/api/auth/reset-password", new { userId = q["userId"], token = q["token"], newPassword = "Another0ne" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    [Fact]
    public async Task 改密碼_其他裝置登出_這個裝置拿到新憑證()
    {
        var email = await RegisterConfirmedAsync(Api.NewEmail("change"));
        var phone = await _anon.LoginAsync(email);
        var laptop = await _anon.LoginAsync(email);

        var (status, _) = await laptop.PostAsync("/api/auth/change-password", new { currentPassword = "Wrong000", newPassword = "Changed0" });
        Assert.Equal(HttpStatusCode.BadRequest, status);

        var result = await laptop.OkAsync(laptop.PostAsync("/api/auth/change-password", new { currentPassword = "Passw0rd", newPassword = "Changed0" }));
        var fresh = laptop.As(result.GetProperty("token").GetString()!);
        Assert.Equal(HttpStatusCode.OK, (await fresh.GetAsync("/api/auth/me")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/auth/me")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await laptop.GetAsync("/api/auth/me")).Status);

        // 登出所有裝置：連這個也登出
        await fresh.OkAsync(fresh.PostAsync("/api/auth/sign-out-everywhere"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await fresh.GetAsync("/api/auth/me")).Status);
    }

    [Fact]
    public async Task 瀏覽器用Cookie登入_改資料的請求要帶防偽標頭()
    {
        var email = await RegisterConfirmedAsync(Api.NewEmail("cookie"));
        var browser = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        var login = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = "Passw0rd" }, Ct);
        login.EnsureSuccessStatusCode();
        var setCookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), c => c.StartsWith("lc_session=", StringComparison.Ordinal));
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);

        // 不用帶 token，Cookie 就代表登入
        var me = await browser.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct);
        Assert.Equal(email, me.GetProperty("data").GetProperty("email").GetString());

        // 改資料：沒帶 X-LineConsole-Client 被擋（防止別的網站偷用 Cookie）
        var blocked = await browser.PutAsJsonAsync("/api/workspace", new { name = "改名" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("CSRF_REJECTED", (await blocked.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("error").GetProperty("code").GetString());

        var req = new HttpRequestMessage(HttpMethod.Put, "/api/workspace") { Content = JsonContent.Create(new { name = "改名" }) };
        req.Headers.Add("X-LineConsole-Client", "web");
        Assert.Equal(HttpStatusCode.OK, (await browser.SendAsync(req, Ct)).StatusCode);

        // 登出：Cookie 清掉
        var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        (await browser.SendAsync(logout, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/auth/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task 展示帳號大家共用_不能改密碼()
    {
        var demo = await _anon.LoginAsync("demo@lineconsole.dev", "Demo1234");
        var (status, body) = await demo.PostAsync("/api/auth/change-password", new { currentPassword = "Demo1234", newPassword = "Hacked00" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("DEMO_ACCOUNT_READONLY", body.GetProperty("error").GetProperty("code").GetString());

        // 忘記密碼也不寄（不然任何人都能從展示信箱拿到重設連結）
        await _anon.OkAsync(_anon.PostAsync("/api/auth/forgot-password", new { email = "demo@lineconsole.dev" }));
        Assert.DoesNotContain(app.Outbox.List("demo@lineconsole.dev"), m => m.Subject.Contains("重設密碼"));

        // 打錯密碼很多次也不會被鎖住
        for (var i = 0; i < 6; i++)
            await _anon.PostAsync("/api/auth/login", new { email = "demo@lineconsole.dev", password = "Wrong123" });
        await _anon.LoginAsync("demo@lineconsole.dev", "Demo1234");
    }
}
