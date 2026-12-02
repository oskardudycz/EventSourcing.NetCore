using Bogus;
using Bogus.DataSets;
using Helpdesk.Api.Incidents;
using Ogooreck.API;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents.Fixtures;

public static class Scenarios
{
    private static readonly Faker Faker = new();
    private static readonly Lorem LoremIpsum = new();

    public static Contact RandomContact() =>
        new(
            Faker.PickRandom<ContactChannel>(),
            Faker.Name.FirstName(),
            Faker.Name.LastName(),
            Faker.Internet.Email(),
            Faker.Phone.PhoneNumber()
        );

    public static TestStep[] LoggedIncident(Guid customerId, Action<Guid>? created = null) =>
        [LogIncident(customerId, RandomContact(), LoremIpsum.Sentence(), created)];

    public static TestStep[] ResolvedIncident(Guid customerId, Guid agentId) =>
        Scenario(LoggedIncident(customerId), ResolveIncident(agentId, Faker.PickRandom<ResolutionType>(), 1));

    public static TestStep[] AcknowledgedIncident(Guid customerId, Guid agentId) =>
        Scenario(ResolvedIncident(customerId, agentId), AcknowledgeIncident(customerId, 2));
}
