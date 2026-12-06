namespace PayCore.ArchitectureTests;

public sealed class DependencyDirectionTests
{
    [Fact]
    public void DomainDoesNotReferenceOuterLayers()
    {
        System.Reflection.AssemblyName[] references = System.Reflection.Assembly.Load("PayCore.Domain").GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name is "PayCore.Application" or "PayCore.Infrastructure" or "PayCore.Api");
    }

    [Fact]
    public void ApplicationReferencesOnlyDomainAndFrameworkAssemblies()
    {
        System.Reflection.AssemblyName[] references = System.Reflection.Assembly.Load("PayCore.Application").GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name is "PayCore.Infrastructure" or "PayCore.Api");
    }

    [Fact]
    public void InfrastructureDoesNotReferenceApi()
    {
        System.Reflection.AssemblyName[] references = System.Reflection.Assembly.Load("PayCore.Infrastructure").GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name == "PayCore.Api");
    }
}
