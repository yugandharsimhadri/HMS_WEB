using System.Reflection;

namespace SivayaanHMS.Tests;

/// <summary>
/// Every test class says which suite it is in (<see cref="TestCategory"/>), so
/// <c>Run-Tests.ps1 -Suite</c> and <c>Run-AllTests.ps1</c> never miss one: a class added
/// without a category fails here, naming it.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public class TestCategoryTests
{
    private static readonly string[] Suites = [TestCategory.Dev, TestCategory.QA, TestCategory.Integration];

    [Fact]
    public void Every_test_class_is_in_exactly_one_suite()
    {
        var wrong = new List<string>();
        foreach (var type in typeof(TestCategoryTests).Assembly.GetTypes().Where(IsTestClass))
        {
            var categories = Traits(type, "Category");
            if (categories.Count != 1 || !Suites.Contains(categories[0]))
                wrong.Add($"{type.Name}: [{string.Join(", ", categories)}]");
        }

        Assert.True(wrong.Count == 0,
            "Give each of these one [Trait(\"Category\", TestCategory.Dev|QA|Integration)] " +
            "(docs/architecture/TESTING.md says which):\n" + string.Join("\n", wrong));
    }

    [Fact]
    public void No_test_method_carries_a_category_of_its_own()
    {
        // One category per class keeps a suite's count the same however it is run; a method
        // tagged on its own would be counted in two suites at once.
        var tagged = typeof(TestCategoryTests).Assembly.GetTypes().Where(IsTestClass)
            .SelectMany(t => t.GetMethods().Where(m => Traits(m, "Category").Count > 0).Select(m => $"{t.Name}.{m.Name}"))
            .ToList();
        Assert.Empty(tagged);
    }

    private static bool IsTestClass(Type type)
        => type is { IsClass: true, IsAbstract: false }
           && type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
               .Any(m => m.GetCustomAttributes<FactAttribute>().Any());

    private static List<string> Traits(MemberInfo member, string name)
        => member.GetCustomAttributesData()
            .Where(a => a.AttributeType == typeof(TraitAttribute)
                        && (string?)a.ConstructorArguments[0].Value == name)
            .Select(a => (string)a.ConstructorArguments[1].Value!)
            .ToList();
}
