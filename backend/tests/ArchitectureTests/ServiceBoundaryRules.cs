using NetArchTest.Rules;

namespace ArchitectureTests;

/// <summary>Services never reference each other's code; they integrate only through ECommerce.Contracts (messages) or HTTP.</summary>
public sealed class ServiceBoundaryRules
{
    [Theory]
    [MemberData(nameof(LayerRules.Services), MemberType = typeof(LayerRules))]
    public void A_service_does_not_reference_other_services(string service)
    {
        var others = LayerRules.ServiceNamespaces().Where(s => s != service).ToArray();
        if (others.Length == 0)
        {
            return; // Only one service so far; the rule starts biting when Customer arrives in P1.
        }

        foreach (var layer in new[] { "Domain", "Application", "Infrastructure", "Api" })
        {
            var result = Types.InAssembly(LayerRules.Load($"{service}.{layer}"))
                .ShouldNot()
                .HaveDependencyOnAny(others)
                .GetResult();

            LayerRules.Assert(result);
        }
    }
}
