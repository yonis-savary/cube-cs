using Cube.IntegrationApp.Models;
using Cube.Security.Providers;
using Cube.Testing;

namespace Cube.IntegrationApp.Tests;

public abstract class IntegrationTestCase : CubeTestCase
{
    public const string Password = "correct horse";

    protected static Customer CreateCustomer(string email = "ada@shop.test", string name = "Ada") =>
        new Customer { Email = email, Name = name, Password = PasswordAuthentication.HashPassword(Password) }.Save();

    protected static Product CreateProduct(string name = "Desk", decimal price = 120m, long stock = 10) =>
        new Product { Name = name, Price = price, Stock = stock }.Save();

    protected async Task<Customer> LoginAs(Customer? customer = null)
    {
        customer ??= CreateCustomer();
        (await PostJson("/login", new { email = customer.Email, password = Password })).AssertOk();
        return customer;
    }
}
