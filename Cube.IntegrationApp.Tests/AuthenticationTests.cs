namespace Cube.IntegrationApp.Tests;

public sealed class AuthenticationTests : IntegrationTestCase
{
    [Fact]
    public async Task ACustomerLogsInAndReadsThemselvesWithoutTheirPassword()
    {
        var customer = await LoginAs();

        var me = await Get("/me");

        me.AssertOk().AssertJson(new { id = customer.Id, email = "ada@shop.test", name = "Ada" });
    }

    [Fact]
    public async Task AWrongPasswordIsRefused()
    {
        CreateCustomer();

        (await PostJson("/login", new { email = "ada@shop.test", password = "wrong" })).AssertUnauthorized();
        (await Get("/me")).AssertUnauthorized();
    }

    [Fact]
    public async Task AnInvalidLoginRequestListsItsErrors()
    {
        var response = await PostJson("/login", new { email = "not an email" });

        response.AssertUnprocessableContent();
        Assert.Contains("email", response.Body);
        Assert.Contains("password", response.Body);
    }

    [Fact]
    public async Task LoggingOutForgetsTheCustomer()
    {
        await LoginAs();

        (await Post("/logout")).AssertNoContent();

        (await Get("/me")).AssertUnauthorized();
    }
}
