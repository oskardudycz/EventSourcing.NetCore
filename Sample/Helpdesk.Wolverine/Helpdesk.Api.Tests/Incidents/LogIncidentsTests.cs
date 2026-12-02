using Bogus;
using Bogus.DataSets;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Helpdesk.Api.Incidents.Logging;
using Helpdesk.Api.Tests.Incidents.Fixtures;
using Shouldly;
using Wolverine.Http;
using Xunit;

namespace Helpdesk.Api.Tests.Incidents;

public class LogIncidentsTests(AppFixture fixture): IntegrationContext(fixture)
{
    [Fact]
    public async Task LogIncident_ShouldSucceed()
    {
        var result = await Host.Scenario(x =>
        {
            x.Post.Json(new LogIncident(customerId, contact, incidentDescription))
                .ToUrl($"/api/customers/{customerId}/incidents/");

            x.StatusCodeShouldBe(201);
        });

        var response = await result.ReadAsJsonAsync<CreationResponse>();
        response.ShouldNotBeNull();
        response!.Url.ShouldStartWith("/api/incidents/");


        await Host.IncidentDetailsShouldBe(
            new IncidentDetails(
                response.GetCreatedId("/api/incidents/"),
                customerId,
                IncidentStatus.Pending,
                [],
                null,
                null,
                null,
                1
            )
        );
    }

    private readonly Guid customerId = Guid.CreateVersion7();

    private readonly Contact contact = new Faker<Contact>().CustomInstantiator(
        f => new Contact(
            f.PickRandom<ContactChannel>(),
            f.Name.FirstName(),
            f.Name.LastName(),
            f.Internet.Email(),
            f.Phone.PhoneNumber()
        )
    ).Generate();

    private readonly string incidentDescription = new Lorem().Sentence();
}
