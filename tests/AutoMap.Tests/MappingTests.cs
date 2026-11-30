using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Collections.Immutable;
using System.Reflection;
using Xunit;

namespace AutoMap.Tests;

public class MappingTests
{
    // ── [Map] basic ───────────────────────────────────────────────────────────

    [Fact]
    public void Map_GeneratesExtensionMethod()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } public string Name { get; set; } = """"; }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } public string Name { get; set; } = """"; public string Internal { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("ToOrderDto", code);
        Assert.Contains("Id = src.Id", code);
        Assert.Contains("Name = src.Name", code);
        Assert.DoesNotContain("Internal", code); // no dest property → not mapped
    }

    [Fact]
    public void Map_CustomMethodName()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [Map(typeof(OrderDto), MethodName = ""AsDto"")]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("AsDto", code);
        Assert.DoesNotContain("ToOrderDto", code);
    }

    [Fact]
    public void Map_MultipleMappingsOnSameClass()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }
    public class OrderSummary { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    [Map(typeof(OrderSummary))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("ToOrderDto", code);
        Assert.Contains("ToOrderSummary", code);
    }

    // ── [MapFrom] ─────────────────────────────────────────────────────────────

    [Fact]
    public void MapFrom_GeneratesExtensionOnSourceType()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public string Customer { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto { public int Id { get; set; } public string Customer { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // Extension method is on Order (source), returning OrderDto
        Assert.Contains("this global::MyApp.Order src", code);
        Assert.Contains("global::MyApp.OrderDto", code);
        Assert.Contains("ToOrderDto", code);
    }

    // ── [MapIgnore] ───────────────────────────────────────────────────────────

    [Fact]
    public void MapIgnore_ExcludesProperty()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public string Secret { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        public int Id { get; set; }
        [MapIgnore] public string Secret { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Id = src.Id", code);
        Assert.DoesNotContain("Secret =", code);
        Assert.Contains("Ignored: Secret", code); // new AM.5 XML doc comment documents ignored properties
    }

    // ── [MapProperty] ─────────────────────────────────────────────────────────

    [Fact]
    public void MapProperty_MapsFromDifferentName()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public string CustomerName { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapProperty(""CustomerName"")]
        public string Client { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Client = src.CustomerName", code);
    }

    [Fact]
    public void MapProperty_InvalidSourceName_ReportsAM002()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public string Name { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapProperty(""NonExistent"")]
        public string Client { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM002");
    }

    [Fact]
    public void MapNamingConvention_AmbiguousSourceMatch_ReportsAM012()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    [MapNamingConvention]
    public class Order
    {
        public string Customer_Name_Value { get; set; } = """";
        public string CustomerNameValue_ { get; set; } = """";
    }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        public string CustomerNameValue { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM012");
    }

    // ── Struct source (no null check) ─────────────────────────────────────────

    [Fact]
    public void Map_StructSource_NoNullCheck()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class PointDto { public int X { get; set; } public int Y { get; set; } }

    [Map(typeof(PointDto))]
    public struct Point { public int X { get; set; } public int Y { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("ArgumentNullException", code);
        Assert.Contains("X = src.X", code);
    }

    // ── Init-only destination properties ─────────────────────────────────────

    [Fact]
    public void Map_InitOnlyDestination_Works()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; init; } public string Name { get; init; } = """"; }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Id = src.Id", code);
        Assert.Contains("Name = src.Name", code);
    }

    // ── Inherited properties ──────────────────────────────────────────────────

    [Fact]
    public void Map_InheritedProperties_AreMapped()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class EntityDto { public int Id { get; set; } public string Name { get; set; } = """"; }
    public abstract class Entity { public int Id { get; set; } }

    [Map(typeof(EntityDto))]
    public class Order : Entity { public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Id = src.Id", code);     // inherited
        Assert.Contains("Name = src.Name", code); // own
    }

    // ── AM001: no property matches ────────────────────────────────────────────

    [Fact]
    public void Map_NoMatchingProperties_ReportsAM001()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public string Foo { get; set; } = """"; }

    [Map(typeof(OrderDto))]
    public class Order { public int Bar { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM001");
    }

    // ── Type mismatch silently skips ──────────────────────────────────────────

    [Fact]
    public void Map_IncompatibleType_ReportsAM004()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public string Id { get; set; } = """"; }  // string

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }  // int — no implicit string→int
}";
        var result = RunGenerator(source);

        // AM004: same property name, incompatible types, no registered mapping
        Assert.Contains(result.Diagnostics, d => d.Id == "AM004");
    }

    // ── Nested object mapping ─────────────────────────────────────────────────

    [Fact]
    public void Map_NestedObject_ResolvesViaKnownMapping()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class AddressDto { public string City { get; set; } = """"; }
    public class OrderDto { public int Id { get; set; } public AddressDto? Address { get; set; } }

    [Map(typeof(AddressDto))]
    public class Address { public string City { get; set; } = """"; }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } public Address? Address { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Address = src.Address?.ToAddressDto()", code);
        Assert.Contains("Id = src.Id", code);
    }

    // ── Collection mapping ────────────────────────────────────────────────────

    [Fact]
    public void Map_ListCollection_ResolvesViaKnownMapping()
    {
        var source = @"
using AutoMap;
using System.Collections.Generic;
namespace MyApp
{
    public class ItemDto { public int Id { get; set; } }
    public class OrderDto { public List<ItemDto> Items { get; set; } = new(); }

    [Map(typeof(ItemDto))]
    public class Item { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public List<Item> Items { get; set; } = new(); }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("using System.Linq", code);
        Assert.Contains("Items = src.Items?.Select(x => x.ToItemDto()).ToList()", code);
    }

    [Fact]
    public void Map_ArrayCollection_ResolvesViaKnownMapping()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class ItemDto { public int Id { get; set; } }
    public class OrderDto { public ItemDto[] Items { get; set; } = System.Array.Empty<ItemDto>(); }

    [Map(typeof(ItemDto))]
    public class Item { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public Item[] Items { get; set; } = System.Array.Empty<Item>(); }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Items = src.Items?.Select(x => x.ToItemDto()).ToArray()", code);
    }

    [Fact]
    public void Map_CollectionNoMapping_ReportsAM004()
    {
        var source = @"
using AutoMap;
using System.Collections.Generic;
namespace MyApp
{
    public class ItemDto { public int Id { get; set; } }
    public class OrderDto { public List<ItemDto> Items { get; set; } = new(); }

    // Note: Item has NO [Map] attribute → can't auto-resolve
    public class Item { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public List<Item> Items { get; set; } = new(); }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM004");
    }

    [Fact]
    public void Map_CollectionHelper_GeneratesIEnumerableExtension()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }
    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("ToOrderDtos(", code);
        Assert.Contains("IEnumerable<global::MyApp.OrderDto>", code);
        Assert.Contains("IEnumerable<global::MyApp.Order>", code);
        Assert.Contains("src.Select(x => x.ToOrderDto())", code);
    }

    [Fact]
    public void Map_CollectionHelper_UsesCorrectMethodName()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class CustomerSummaryDto { public string Name { get; set; } = """"; }
    [Map(typeof(CustomerSummaryDto))]
    public class Customer { public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("ToCustomerSummaryDtos(", code);
        Assert.Contains("src.Select(x => x.ToCustomerSummaryDto())", code);
    }

    // ── Reverse mapping ───────────────────────────────────────────────────────

    [Fact]
    public void Reverse_SimpleRecord_GeneratesReverseMethod()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public record OrderDto(int Id, string CustomerName);
    [Map(typeof(OrderDto), Reverse = true)]
    public record Order(int Id, string CustomerName);
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("public static global::MyApp.Order ToOrder(this global::MyApp.OrderDto src)", code);
        Assert.Contains("new global::MyApp.Order(src.Id, src.CustomerName)", code);
    }

    [Fact]
    public void Reverse_BothDirectionsWork()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public string CustomerName { get; set; } = """"; }
    [MapFrom(typeof(Order), Reverse = true)]
    public class OrderDto { public int Id { get; set; } public string CustomerName { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("public static global::MyApp.OrderDto ToOrderDto(this global::MyApp.Order src)", code);
        Assert.Contains("public static global::MyApp.Order ToOrder(this global::MyApp.OrderDto src)", code);
        Assert.Contains("CustomerName = src.CustomerName", code);
    }

    [Fact]
    public void Reverse_MapIgnore_SkippedInReverse()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public string Secret { get; set; } = """"; }

    [MapFrom(typeof(Order), Reverse = true)]
    public class OrderDto
    {
        public int Id { get; set; }
        [MapIgnore] public string Secret { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("public static global::MyApp.Order ToOrder(this global::MyApp.OrderDto src)", code);
        Assert.Contains("Id = src.Id", code);
        Assert.DoesNotContain("Secret = src.Secret", code);
    }

    [Fact]
    public void Reverse_MapWith_SkippedInReverse()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public decimal Price { get; set; } }

    [MapFrom(typeof(Order), Reverse = true)]
    public class OrderDto
    {
        public int Id { get; set; }
        [MapWith(""src.Price.ToString(\""C2\"")"")]
        public string PriceLabel { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("public static global::MyApp.Order ToOrder(this global::MyApp.OrderDto src)", code);
        Assert.Contains(@"PriceLabel = src.Price.ToString(""C2"")", code);
        Assert.DoesNotContain("Price = src.PriceLabel", code);
    }

    [Fact]
    public void Reverse_MethodNameCorrect()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [Map(typeof(OrderDto), Reverse = true)]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("public static global::MyApp.Order ToOrder(this global::MyApp.OrderDto src)", code);
        Assert.DoesNotContain("public static global::MyApp.Order ToOrderDto(this global::MyApp.OrderDto src)", code);
    }

    [Fact]
    public void Reverse_MapProperty_UsesOriginalSourceName()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public string CustomerName { get; set; } = """"; }

    [MapFrom(typeof(Order), Reverse = true)]
    public class OrderDto
    {
        [MapProperty(""CustomerName"")]
        public string Client { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Client = src.CustomerName", code);
        Assert.Contains("CustomerName = src.Client", code);
    }

    [Fact]
    public void Reverse_NoReverseProperties_ReportsAM007()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public decimal Price { get; set; } }

    [MapFrom(typeof(Order), Reverse = true)]
    public class OrderDto
    {
        [MapWith(""src.Price.ToString(\""C2\"")"")]
        public string PriceLabel { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM007");
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("public static global::MyApp.Order ToOrder(this global::MyApp.OrderDto src)", code);
    }

    // ── IAutoMapper<TSource, TResult> ─────────────────────────────────────────

    [Fact]
    public void Map_GeneratesIAutoMapperImplementation()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("IAutoMapper<global::MyApp.Order, global::MyApp.OrderDto>", code);
        Assert.Contains("OrderToOrderDtoMapper", code);
        Assert.Contains("static readonly", code);
        Assert.Contains("Instance", code);
    }

    [Fact]
    public void Map_IAutoMapperInterface_IsEmitted()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }
    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        var interfaceFile = GetGeneratedSource(result, "AutoMapInterface.g.cs");
        Assert.Contains("IAutoMapper<in TSource, out TResult>", interfaceFile);
        Assert.Contains("TResult Map(TSource source)", interfaceFile);
    }

    // ── Constructor mapping ───────────────────────────────────────────────────

    [Fact]
    public void Map_PositionalRecord_UsesConstructorSyntax()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public record OrderDto(int Id, string Customer);

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } public string Customer { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // Should use ctor syntax, not object initializer
        Assert.Contains("new global::MyApp.OrderDto(src.Id, src.Customer)", code);
    }

    [Fact]
    public void Map_PositionalRecord_CaseInsensitiveCtorParam()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public record OrderDto(int id, string customer);

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } public string Customer { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("new global::MyApp.OrderDto(src.Id, src.Customer)", code);
    }

    [Fact]
    public void Map_CtorParam_NoSourceMatch_EmitsAM005()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public record OrderDto(int Id, string MissingField);

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM005");
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // Unmatched param gets 'default'
        Assert.Contains("default", code);
    }

    [Fact]
    public void Map_MapConstructorAttribute_ForcesCtorMapping()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    [MapConstructor]
    public class OrderDto
    {
        public int Id { get; }
        public string Name { get; }
        public OrderDto() { }
        public OrderDto(int id, string name) { Id = id; Name = name; }
    }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("new global::MyApp.OrderDto(src.Id, src.Name)", code);
    }

    [Fact]
    public void Map_CtorWithExtraInitProps_EmitsMixed()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto
    {
        public string Tag { get; set; } = """";
        public OrderDto(int id) { Id = id; }
        public int Id { get; }
    }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } public string Tag { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // Ctor param + init property mixed
        Assert.Contains("new global::MyApp.OrderDto(src.Id)", code);
        Assert.Contains("Tag = src.Tag", code);
    }

    // ── [MapWhen] conditional mapping ─────────────────────────────────────────

    [Fact]
    public void MapWhen_BasicCondition_WrapsInTernary()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public bool IsActive { get; set; } public string Name { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapWhen(""src.IsActive"")]
        public string Name { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("src.IsActive ? src.Name : default", code);
    }

    [Fact]
    public void MapWhen_WithFallback_UsesFallback()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public bool IsPremium { get; set; } public string Tag { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapWhen(""src.IsPremium"", Fallback = ""\""Standard\"""")]
        public string Tag { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"src.IsPremium ? src.Tag : ""Standard""", code);
    }

    [Fact]
    public void MapWhen_WithMapWith_MapWithBecomesTrue()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public bool IsActive { get; set; } public decimal Price { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapWhen(""src.IsActive"")]
        [MapWith(""src.Price.ToString(\""C2\"")"")]
        public string PriceFormatted { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"src.IsActive ? src.Price.ToString(""C2"") : default", code);
    }

    [Fact]
    public void MapWhen_OnFlattenedProp_WrapsFlattened()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Customer { public string Name { get; set; } = """"; }
    public class Order    { public bool IsKnown { get; set; } public Customer? Customer { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapWhen(""src.IsKnown"", Fallback = ""\""Anonymous\"""")]
        public string CustomerName { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"src.IsKnown ? src.Customer?.Name : ""Anonymous""", code);
    }

    [Fact]
    public void MapWhen_WithMapIgnore_IgnoreWins()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public bool Flag { get; set; } public string Tag { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapIgnore]
        [MapWhen(""src.Flag"")]
        public string Tag { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("Tag", code);
    }

    [Fact]
    public void MapWhen_NoFallback_EmitsDefault()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public bool IsActive { get; set; } public int Count { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapWhen(""src.IsActive"")]
        public int Count { get; set; }
    }
}";
        var result = RunGenerator(source);

        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("src.IsActive ? src.Count : default", code);
    }

    // ── Enum mapping ──────────────────────────────────────────────────────────

    [Fact]
    public void Map_CrossEnum_MappedByName()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public enum OrderStatus    { Pending, Active, Cancelled }
    public enum OrderStatusDto { Pending, Active, Cancelled }

    public class Order    { public int Id { get; set; } public OrderStatus Status { get; set; } }
    public class OrderDtoC { public int Id { get; set; } public OrderStatusDto Status { get; set; } }

    [Map(typeof(OrderDtoC))]
    public class OrderSrc { public int Id { get; set; } public OrderStatus Status { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("switch", code);
        Assert.Contains("global::MyApp.OrderStatus.Pending => global::MyApp.OrderStatusDto.Pending", code);
        Assert.Contains("global::MyApp.OrderStatus.Active => global::MyApp.OrderStatusDto.Active", code);
        Assert.Contains("var unmapped => throw new global::System.ArgumentOutOfRangeException(\"Status\", unmapped,", code);
        Assert.DoesNotContain("_ => default", code);
    }

    [Fact]
    public void Map_CrossEnum_MapEnumRename()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public enum SrcStatus { [MapEnum(""Running"")] Active, Done }
    public enum DstStatus { Running, Done }

    [MapFrom(typeof(SrcStatus))]
    public class Dummy { }  // just to pull in the attribute

    public class Order    { public SrcStatus Status { get; set; } }
    public class OrderDto { public DstStatus Status { get; set; } }

    [Map(typeof(OrderDto))]
    public class OrderSrc { public SrcStatus Status { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // [MapEnum("Running")] on Active → should map to DstStatus.Running
        Assert.Contains("global::MyApp.SrcStatus.Active => global::MyApp.DstStatus.Running", code);
        Assert.Contains("global::MyApp.SrcStatus.Done => global::MyApp.DstStatus.Done", code);
    }

    [Fact]
    public void Map_CrossEnum_UnmatchedValue_EmitsAM006()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public enum SrcStatus { Active, Pending, Unknown }
    public enum DstStatus { Active, Pending }  // no Unknown

    public class OrderSrc { public SrcStatus Status { get; set; } }
    public class OrderDto { public DstStatus Status { get; set; } }

    [Map(typeof(OrderDto))]
    public class OrderMap { public SrcStatus Status { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM006" && d.Severity == DiagnosticSeverity.Warning);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("SrcStatus.Unknown =>", code);
        Assert.Contains("var unmapped => throw new global::System.ArgumentOutOfRangeException", code);
    }

    [Fact]
    public void Strict_CrossEnum_UnmatchedValue_AM006IsError()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public enum Role    { User, Admin, SuperAdmin }
    public enum RoleDto { User, Admin }
    public record UserDto(int Id, RoleDto Role);
    public class User { public int Id { get; set; } public Role Role { get; set; } }

    [MapExternal(typeof(User), typeof(UserDto), Strict = true)]
    internal static class Mappings { }
}";
        var result = RunGenerator(source);

        var am006 = Assert.Single(result.Diagnostics, d => d.Id == "AM006");
        Assert.Equal(DiagnosticSeverity.Error, am006.Severity);
        Assert.Contains("SuperAdmin", am006.GetMessage());
    }

    // ── Constructor mapping with conversions (enum / nullable enum / nested / collection) ──

    private const string UnitModel = @"
using System;
using System.Collections.Generic;
using AutoMap;
namespace MyApp
{
    public enum UnitKind    { Room, WholeProperty }
    public enum UnitKindDto { Room, WholeProperty }
";

    [Fact]
    public void CtorMapping_EnumParam_ConvertsByName_CompilesAndRuns()
    {
        var source = UnitModel + @"
    public sealed class Unit
    {
        public Unit(Guid id, string name, UnitKind kind) { Id = id; Name = name; Kind = kind; }
        public Guid Id { get; }
        public string Name { get; }
        public UnitKind Kind { get; }
    }
    public sealed record UnitDto(Guid Id, string Name, UnitKindDto Kind);

    [MapExternal(typeof(Unit), typeof(UnitDto))]
    internal static class ResponseMappings { }

    public static class Probe
    {
        public static string Run() => new Unit(Guid.Empty, ""Flat 1"", UnitKind.WholeProperty).ToUnitDto().ToString();
        public static void Unknown() => new Unit(Guid.Empty, ""x"", (UnitKind)42).ToUnitDto();
    }
}";
        var (result, assembly) = RunGeneratorAndCompile(source);

        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("new global::MyApp.UnitDto(src.Id, src.Name, src.Kind switch {", code);
        Assert.Equal(
            "UnitDto { Id = 00000000-0000-0000-0000-000000000000, Name = Flat 1, Kind = WholeProperty }",
            InvokeProbe(assembly, "Run"));

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => InvokeProbe(assembly, "Unknown"));
        Assert.Equal("Kind", ex.ParamName);
        Assert.Equal(42, (int)ex.ActualValue!);
    }

    [Fact]
    public void CtorMapping_NullableEnumParam_CompilesAndRuns()
    {
        var source = UnitModel + @"
    public sealed record UnitDto(string Name, UnitKindDto? Kind, UnitKindDto? Fallback);

    [Map(typeof(UnitDto))]
    public sealed class Unit
    {
        public string Name { get; set; } = """";
        public UnitKind? Kind { get; set; }
        public UnitKind Fallback { get; set; }
    }

    public static class Probe
    {
        public static string WithValue() => new Unit { Name = ""a"", Kind = UnitKind.WholeProperty, Fallback = UnitKind.Room }.ToUnitDto().ToString();
        public static string WithNull() => new Unit { Name = ""b"", Kind = null }.ToUnitDto().ToString();
    }
}";
        var (_, assembly) = RunGeneratorAndCompile(source);

        Assert.Equal("UnitDto { Name = a, Kind = WholeProperty, Fallback = Room }", InvokeProbe(assembly, "WithValue"));
        Assert.Equal("UnitDto { Name = b, Kind = , Fallback = Room }", InvokeProbe(assembly, "WithNull"));
    }

    [Fact]
    public void InitializerMapping_NullableEnum_CompilesAndRuns()
    {
        var source = UnitModel + @"
    public class UnitDto { public UnitKindDto? Kind { get; set; } }

    [Map(typeof(UnitDto))]
    public class Unit { public UnitKind? Kind { get; set; } }

    public static class Probe
    {
        public static string Run() => new Unit { Kind = UnitKind.Room }.ToUnitDto().Kind + ""|"" + new Unit().ToUnitDto().Kind;
    }
}";
        var (result, assembly) = RunGeneratorAndCompile(source);

        Assert.DoesNotContain(result.Diagnostics, d => d.Id == "AM004");
        Assert.Equal("Room|", InvokeProbe(assembly, "Run"));
    }

    [Fact]
    public void CtorMapping_NestedAndCollectionParams_CompilesAndRuns()
    {
        var source = UnitModel + @"
    public sealed record RoomDto(string Name, UnitKindDto Kind);
    public sealed record UnitDto(string Name, RoomDto Main, List<RoomDto> Rooms, RoomDto[] Spare);

    [Map(typeof(RoomDto))]
    public class Room { public string Name { get; set; } = """"; public UnitKind Kind { get; set; } }

    [Map(typeof(UnitDto))]
    public class Unit
    {
        public string Name { get; set; } = """";
        public Room Main { get; set; } = new Room();
        public List<Room> Rooms { get; set; } = new List<Room>();
        public List<Room> Spare { get; set; } = new List<Room>();
    }

    public static class Probe
    {
        public static string Run()
        {
            var dto = new Unit
            {
                Name = ""House"",
                Main = new Room { Name = ""Lounge"", Kind = UnitKind.WholeProperty },
                Rooms = new List<Room> { new Room { Name = ""R1"" }, new Room { Name = ""R2"" } },
                Spare = new List<Room> { new Room { Name = ""S1"" } },
            }.ToUnitDto();
            return dto.Main + ""|"" + string.Join("","", dto.Rooms) + ""|"" + dto.Spare[0];
        }
    }
}";
        var (result, assembly) = RunGeneratorAndCompile(source);

        Assert.DoesNotContain(result.Diagnostics, d => d.Id is "AM004" or "AM005");
        Assert.Equal(
            "RoomDto { Name = Lounge, Kind = WholeProperty }|RoomDto { Name = R1, Kind = Room },RoomDto { Name = R2, Kind = Room }|RoomDto { Name = S1, Kind = Room }",
            InvokeProbe(assembly, "Run"));
    }

    [Fact]
    public void CrossEnum_UnmatchedSourceMember_ThrowsInsteadOfDefault()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public enum Role    { User, Admin, SuperAdmin }
    public enum RoleDto { User, Admin }
    public class UserDto { public RoleDto Role { get; set; } }

    [Map(typeof(UserDto))]
    public class User { public Role Role { get; set; } }

    public static class Probe
    {
        public static string Admin() => new User { Role = Role.Admin }.ToUserDto().Role.ToString();
        public static void SuperAdmin() => new User { Role = Role.SuperAdmin }.ToUserDto();
    }
}";
        var (result, assembly) = RunGeneratorAndCompile(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM006" && d.Severity == DiagnosticSeverity.Warning);
        Assert.Equal("Admin", InvokeProbe(assembly, "Admin"));
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => InvokeProbe(assembly, "SuperAdmin"));
        Assert.Equal("Role", ex.ParamName);
    }

    [Fact]
    public void Map_SameEnumType_StillMapsDirectly()
    {
        // Same enum type → identity conversion → should NOT emit switch expression
        var source = @"
using AutoMap;
namespace MyApp
{
    public enum Status { Active, Inactive }
    public class OrderDto { public Status Status { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public Status Status { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Status = src.Status", code);
        Assert.DoesNotContain("switch", code);
    }

    // ── Flattening ────────────────────────────────────────────────────────────

    [Fact]
    public void Flatten_OneLevel_MapsAutomatically()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Customer { public string Name { get; set; } = """"; }
    public class Order    { public int Id { get; set; } public Customer Customer { get; set; } = new(); }

    [MapFrom(typeof(Order))]
    public class OrderDto { public int Id { get; set; } public string CustomerName { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("CustomerName = src.Customer?.Name", code);
        Assert.Contains("Id = src.Id", code);
        Assert.Contains("/// Flattened: CustomerName (src.Customer?.Name)", code);
    }

    [Fact]
    public void GeneratedMethod_HasSummaryDocComment()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public string Name { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto { public int Id { get; set; } public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("/// <summary>", code);
        Assert.Contains("/// Maps <see cref=\"Order\"/> to <see cref=\"OrderDto\"/>.", code);
        // Simple 1:1 mapping — no Flattened/Defaulted/Ignored/Custom lines
        Assert.DoesNotContain("/// Flattened:", code);
        Assert.DoesNotContain("/// Defaulted:", code);
        Assert.DoesNotContain("/// Ignored:", code);
        Assert.DoesNotContain("/// Custom:", code);
    }

    [Fact]
    public void GeneratedMethod_DocComment_ListsDefaultedAndCustomProperties()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public string? Count { get; set; } public decimal Price { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        public int Id { get; set; }
        [MapDefault(""\""0\"""")]
        public string Count { get; set; } = """";
        [MapWith(""src.Price.ToString(\""C2\"")"")]
        public string PriceFormatted { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("/// Defaulted: Count (?? \"0\")", code);
        Assert.Contains("/// Custom: PriceFormatted ([MapWith])", code);
    }

    [Fact]
    public void Flatten_TwoLevels_MapsAutomatically()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Address  { public string City { get; set; } = """"; }
    public class Customer { public Address Address { get; set; } = new(); }
    public class Order    { public Customer Customer { get; set; } = new(); }

    [MapFrom(typeof(Order))]
    public class OrderDto { public string CustomerAddressCity { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("CustomerAddressCity = src.Customer?.Address?.City", code);
    }

    [Fact]
    public void Flatten_DirectMatchTakesPriorityOverFlatten()
    {
        // If source has a direct property CustomerName, use it — don't flatten
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Customer { public string Name { get; set; } = """"; }
    public class Order
    {
        public string CustomerName { get; set; } = """"; // direct match
        public Customer Customer { get; set; } = new(); // flatten candidate
    }

    [MapFrom(typeof(Order))]
    public class OrderDto { public string CustomerName { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // Direct match wins — no null-conditional
        Assert.Contains("CustomerName = src.CustomerName", code);
        Assert.DoesNotContain("src.Customer?.Name", code);
    }

    [Fact]
    public void Flatten_ValueTypeIntermediate_NoNullConditional()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public struct Point { public int X { get; set; } public int Y { get; set; } }
    public class Shape  { public Point Center { get; set; } }

    [MapFrom(typeof(Shape))]
    public class ShapeDto { public int CenterX { get; set; } public int CenterY { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // Struct → no null-conditional
        Assert.Contains("CenterX = src.Center.X", code);
        Assert.Contains("CenterY = src.Center.Y", code);
    }

    // ── [MapDefault] null substitution ───────────────────────────────────────

    [Fact]
    public void MapDefault_OnNormalProp_EmitsNullCoalescing()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public string? Name { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapDefault(""\""Unknown\"""")]
        public string Name { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"Name = src.Name ?? ""Unknown""", code);
    }

    [Fact]
    public void MapDefault_OnFlattenedProp_EmitsNullCoalescing()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Customer { public string? Name { get; set; } }
    public class Order    { public Customer? Customer { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapDefault(""\""Guest\"""")]
        public string CustomerName { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"CustomerName = src.Customer?.Name ?? ""Guest""", code);
    }

    [Fact]
    public void MapDefault_WithMapIgnore_IgnoreWins()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public string? Tag { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapIgnore]
        [MapDefault(""\""x\"""")]
        public string Tag { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("Tag", code);
    }

    // ── [MapWith] custom expression ───────────────────────────────────────────

    [Fact]
    public void MapWith_EmitsCustomExpression()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public decimal Price { get; set; } public int Id { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        public int Id { get; set; }
        [MapWith(""src.Price.ToString(\""C2\"")"")]
        public string PriceFormatted { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"PriceFormatted = src.Price.ToString(""C2"")", code);
        Assert.Contains("Id = src.Id", code);
    }

    [Fact]
    public void MapWith_DoesNotRequireMatchingSourceProperty()
    {
        // [MapWith] should work even if no source property with that name exists
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        public int Id { get; set; }
        [MapWith(""42"")]
        public int Computed { get; set; }
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Computed = 42", code);
    }

    [Fact]
    public void MapWith_WithMapIgnore_MapIgnoreWins()
    {
        // [MapIgnore] takes priority over [MapWith] — both can't coexist but MapIgnore is checked first
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        public int Id { get; set; }
        [MapIgnore]
        [MapWith(""99"")]
        public int ShouldBeIgnored { get; set; }
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("ShouldBeIgnored =", code);
        Assert.Contains("Ignored: ShouldBeIgnored", code); // new XML doc comment documents ignored properties
    }

    [Fact]
    public void MapWith_WithConstructorMapping_Works()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public decimal Price { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        public int Id { get; set; }
        [MapWith(""src.Price * 100m"")]
        public decimal PricePence { get; set; }
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("PricePence = src.Price * 100m", code);
        Assert.Contains("Id = src.Id", code);
    }

    // ── Implicit numeric widening ─────────────────────────────────────────────

    [Fact]
    public void Map_ImplicitWidening_Mapped()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public long Id { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }  // int → long implicit
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Id = src.Id", code);
    }

    // ── [TrimStrings] value transformer ──────────────────────────────────────

    [Fact]
    public void TrimStrings_OnSourceType_TrimsAllStringProps()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public string Name { get; set; } = """"; public string Tag { get; set; } = """"; public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    [TrimStrings]
    public class Order { public string Name { get; set; } = """"; public string Tag { get; set; } = """"; public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Name = src.Name?.Trim()", code);
        Assert.Contains("Tag = src.Tag?.Trim()", code);
        Assert.Contains("Id = src.Id", code); // non-string not trimmed
    }

    [Fact]
    public void TrimStrings_OnDestType_TrimsAllStringProps()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public string Name { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    [TrimStrings]
    public class OrderDto { public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Name = src.Name?.Trim()", code);
    }

    [Fact]
    public void TrimStrings_MapWithOverrides_TrimNotApplied()
    {
        // [MapWith] takes priority — user-supplied expression should not be trimmed
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public string Name { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    [TrimStrings]
    public class OrderDto
    {
        [MapWith(""src.Name.ToUpper()"")]
        public string Name { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("src.Name.ToUpper()", code);
        Assert.DoesNotContain("Trim()", code);
    }

    // ── [MapFormat] formatting shorthand ─────────────────────────────────────

    [Fact]
    public void MapFormat_ValueType_EmitsDotToString()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public decimal Price { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapFormat(""C2"")]
        public string Price { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"Price = src.Price.ToString(""C2"")", code);
    }

    [Fact]
    public void MapFormat_ReferenceType_EmitsNullConditionalToString()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public System.DateTime? ShippedAt { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapFormat(""yyyy-MM-dd"")]
        public string ShippedAt { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"ShippedAt = src.ShippedAt?.ToString(""yyyy-MM-dd"")", code);
    }

    [Fact]
    public void MapFormat_WithMapWhen_WrapsInTernary()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public bool IsShipped { get; set; } public System.DateTime ShippedAt { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapFormat(""yyyy-MM-dd"")]
        [MapWhen(""src.IsShipped"", Fallback = ""\""N/A\"""")]
        public string ShippedAt { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains(@"src.IsShipped ? src.ShippedAt.ToString(""yyyy-MM-dd"") : ""N/A""", code);
    }

    // ── IMapFrom<T> convention ────────────────────────────────────────────────

    [Fact]
    public void IMapFrom_Interface_GeneratesMapping()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } public string Name { get; set; } = """"; }

    public class OrderDto : IMapFrom<Order>
    {
        public int Id { get; set; }
        public string Name { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("ToOrderDto", code);
        Assert.Contains("Id = src.Id", code);
        Assert.Contains("Name = src.Name", code);
    }

    [Fact]
    public void IMapFrom_AndMapFrom_NoDuplicate()
    {
        // When both [MapFrom] and IMapFrom<T> are present, should only generate one method
        var source = @"
using AutoMap;
namespace MyApp
{
    public class Order { public int Id { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto : IMapFrom<Order>
    {
        public int Id { get; set; }
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // Count occurrences of ToOrderDto method signatures — should be exactly 1
        var count = System.Text.RegularExpressions.Regex.Matches(code, @"public static.*ToOrderDto\(").Count;
        Assert.Equal(1, count);
    }

    // ── Partial method hooks ──────────────────────────────────────────────────

    [Fact]
    public void PartialHook_DeclarationEmitted()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("static partial void OnToOrderDto(", code);
        Assert.Contains("var result = new", code);
        Assert.Contains("OnToOrderDto(src, result);", code);
        Assert.Contains("return result;", code);
    }

    [Fact]
    public void PartialHook_CustomMethodName_UsesMethodName()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [Map(typeof(OrderDto), MethodName = ""AsDto"")]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("static partial void OnAsDto(", code);
        Assert.Contains("OnAsDto(src, result);", code);
    }

    // ── Strict mode ───────────────────────────────────────────────────────────

    [Fact]
    public void GlobalNamespace_IAutoMapper_ClassNameHasNoGlobalPrefix()
    {
        // Regression: types in the global namespace (no enclosing namespace declaration)
        // caused SimpleName() to return "global::Order" verbatim, producing invalid
        // "public sealed class global::OrderToOrderDtoMapper" in the generated file.
        var source = @"
using AutoMap;

public class OrderDto { public int Id { get; set; } }

[Map(typeof(OrderDto))]
public class Order { public int Id { get; set; } }
";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        // The mapper class name must not contain the global:: qualifier
        Assert.DoesNotContain("class global::", code);
        Assert.Contains("sealed class OrderToOrderDtoMapper", code);
        Assert.Contains("ToOrderDto", code);
    }


    [Fact]
    public void Strict_NoMappedProps_IsError()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public string Description { get; set; } = """"; }

    [Map(typeof(OrderDto), Strict = true)]
    public class Order { public int Id { get; set; } } // no matching props
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM001" && d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
    }

    [Fact]
    public void Strict_False_NoMappedProps_IsWarning()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public string Description { get; set; } = """"; }

    [Map(typeof(OrderDto), Strict = false)]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM001" && d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Warning);
        Assert.DoesNotContain(result.Diagnostics, d => d.Id == "AM001" && d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
    }

    // ── GenerateProjection (IQueryable projection expressions) ──────────────

    [Fact]
    public void GenerateProjection_SimplePropertyMapping_GeneratesExpressionAndQueryableHelper()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } public string Name { get; set; } = """"; }

    [Map(typeof(OrderDto), GenerateProjection = true)]
    public class Order { public int Id { get; set; } public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.DoesNotContain(result.Diagnostics, d => d.Id == "AM008");
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Expression<Func<global::MyApp.Order, global::MyApp.OrderDto>> ToOrderDtoExpression", code);
        Assert.Contains("Id = src.Id", code);
        Assert.Contains("Name = src.Name", code);
        Assert.Contains("IQueryable<global::MyApp.OrderDto> ProjectToOrderDto(this IQueryable<global::MyApp.Order> source)", code);
        Assert.Contains("source.Select(ToOrderDtoExpression)", code);
    }

    [Fact]
    public void GenerateProjection_NotRequested_NoExpressionEmitted()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("Expression<Func<", code);
        Assert.DoesNotContain("ProjectToOrderDto", code);
    }

    [Fact]
    public void GenerateProjection_ConstructorMapping_IsSupported()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto
    {
        public OrderDto(int id, string name) { Id = id; Name = name; }
        public int Id { get; }
        public string Name { get; }
    }

    [Map(typeof(OrderDto), GenerateProjection = true)]
    public class Order { public int Id { get; set; } public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.DoesNotContain(result.Diagnostics, d => d.Id == "AM008");
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Expression<Func<global::MyApp.Order, global::MyApp.OrderDto>> ToOrderDtoExpression", code);
        Assert.Contains("new global::MyApp.OrderDto(src.Id, src.Name)", code);
    }

    [Fact]
    public void GenerateProjection_NestedMapping_ReportsAM008AndSkipsExpression()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class AddressDto { public string City { get; set; } = """"; }
    [Map(typeof(AddressDto))]
    public class Address { public string City { get; set; } = """"; }

    public class OrderDto { public int Id { get; set; } public AddressDto ShippingAddress { get; set; } = new(); }

    [Map(typeof(OrderDto), GenerateProjection = true)]
    public class Order { public int Id { get; set; } public Address ShippingAddress { get; set; } = new(); }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM008");
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("ToOrderDtoExpression", code);
        // The instance ToOrderDto() extension method is unaffected by the skipped projection.
        Assert.Contains("public static global::MyApp.OrderDto ToOrderDto(this global::MyApp.Order src)", code);
    }

    [Fact]
    public void GenerateProjection_TrimStrings_ReportsAM008AndSkipsExpression()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public string Name { get; set; } = """"; }

    [Map(typeof(OrderDto), GenerateProjection = true)]
    [TrimStrings]
    public class Order { public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Contains(result.Diagnostics, d => d.Id == "AM008");
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("ToOrderDtoExpression", code);
    }

    [Fact]
    public void GenerateProjection_MapDefault_IsSupported()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { [MapDefault(""\""N/A\"""")] public string Name { get; set; } = """"; }

    [Map(typeof(OrderDto), GenerateProjection = true)]
    public class Order { public string? Name { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.DoesNotContain(result.Diagnostics, d => d.Id == "AM008");
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("ToOrderDtoExpression", code);
        Assert.Contains("src.Name ?? \"N/A\"", code);
    }

    // ── Dictionary mapping ────────────────────────────────────────────────────

    [Fact]
    public void Dictionary_SameValueType_GeneratesToDictionary()
    {
        var source = @"
using System.Collections.Generic;
using AutoMap;
namespace MyApp
{
    public class OrderDto { public Dictionary<string, int> Scores { get; set; } = new(); }

    [Map(typeof(OrderDto))]
    public class Order { public IDictionary<string, int> Scores { get; set; } = new Dictionary<string, int>(); }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Scores = src.Scores?.ToDictionary(kv => kv.Key, kv => kv.Value)", code);
    }

    [Fact]
    public void Dictionary_MappedValueType_GeneratesToDictionaryWithConversion()
    {
        var source = @"
using System.Collections.Generic;
using AutoMap;
namespace MyApp
{
    public class ItemDto { public int Id { get; set; } }

    [Map(typeof(ItemDto))]
    public class Item { public int Id { get; set; } }

    public class OrderDto { public Dictionary<string, ItemDto> Items { get; set; } = new(); }

    [Map(typeof(OrderDto))]
    public class Order { public Dictionary<string, Item> Items { get; set; } = new(); }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Items = src.Items?.ToDictionary(kv => kv.Key, kv => kv.Value.ToItemDto())", code);
    }

    [Fact]
    public void Dictionary_MismatchedKeyType_IsSkippedNotCrashing()
    {
        var source = @"
using System.Collections.Generic;
using AutoMap;
namespace MyApp
{
    public class OrderDto { public Dictionary<int, int> Scores { get; set; } = new(); }

    [Map(typeof(OrderDto))]
    public class Order { public Dictionary<string, int> Scores { get; set; } = new(); }
}";
        var result = RunGenerator(source);

        // Mismatched key types can't be reconciled — treated like any other incompatible
        // property type and silently skipped (AM001 fires since it's the only property).
        Assert.Contains(result.Diagnostics, d => d.Id == "AM001");
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("Scores", code);
    }

    // ── [MapNamingConvention] ─────────────────────────────────────────────────

    [Fact]
    public void MapNamingConvention_MatchesSnakeCaseSourceProperty()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    [MapNamingConvention]
    public class Order { public string customer_name { get; set; } = """"; }

    [MapFrom(typeof(Order))]
    public class OrderDto { public string CustomerName { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("CustomerName = src.customer_name", code);
    }

    // ── [MapConverter] ────────────────────────────────────────────────────────

    [Fact]
    public void MapConverter_CallsStaticConversionMethod()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public static class MoneyConverter
    {
        public static string ToDisplayString(decimal value) => value.ToString(""C2"");
    }

    public class Order { public decimal Price { get; set; } }

    [MapFrom(typeof(Order))]
    public class OrderDto
    {
        [MapConverter(typeof(MoneyConverter), ""ToDisplayString"")]
        public string Price { get; set; } = """";
    }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("Price = global::MyApp.MoneyConverter.ToDisplayString(src.Price)", code);
    }

    // ── [MapExternal] ─────────────────────────────────────────────────────────

    [Fact]
    public void MapExternal_GeneratesMappingBetweenTwoUnrelatedTypes()
    {
        var source = @"
using AutoMap;
namespace ExternalLib
{
    public class ExternalOrder { public int Id { get; set; } public string Name { get; set; } = """"; }
}
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } public string Name { get; set; } = """"; }

    [MapExternal(typeof(ExternalLib.ExternalOrder), typeof(OrderDto))]
    public static class ExternalMaps { }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("ToOrderDto", code);
        Assert.Contains("Id = src.Id", code);
        Assert.Contains("Name = src.Name", code);
    }

    [Fact]
    public void MapExternal_Reverse_GeneratesBothDirections()
    {
        var source = @"
using AutoMap;
namespace ExternalLib
{
    public class ExternalOrder { public int Id { get; set; } }
}
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [MapExternal(typeof(ExternalLib.ExternalOrder), typeof(OrderDto), Reverse = true)]
    public static class ExternalMaps { }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("ToOrderDto", code);
        Assert.Contains("ToExternalOrder", code);
    }

    // ── GenerateUpdate — UpdateFrom(src) in-place patch ─────────────────────────

    [Fact]
    public void GenerateUpdate_EmitsUpdateFromMethod()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } public string Name { get; set; } = """"; }

    [Map(typeof(OrderDto), GenerateUpdate = true)]
    public class Order { public int Id { get; set; } public string Name { get; set; } = """"; }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("public static global::MyApp.OrderDto UpdateFrom(this global::MyApp.OrderDto dest, global::MyApp.Order src)", code);
        Assert.Contains("dest.Id = src.Id;", code);
        Assert.Contains("dest.Name = src.Name;", code);
        Assert.Contains("return dest;", code);
    }

    [Fact]
    public void GenerateUpdate_False_DoesNotEmitUpdateFromMethod()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.DoesNotContain("UpdateFrom", code);
    }

    [Fact]
    public void GenerateUpdate_OnMapExternal_EmitsUpdateFromMethod()
    {
        var source = @"
using AutoMap;
namespace ExternalLib
{
    public class ExternalOrder { public int Id { get; set; } }
}
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }

    [MapExternal(typeof(ExternalLib.ExternalOrder), typeof(OrderDto), GenerateUpdate = true)]
    public static class ExternalMaps { }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("UpdateFrom(this global::MyApp.OrderDto dest, global::ExternalLib.ExternalOrder src)", code);
    }

    // ── AutoMapGraph — compile-time mapping dependency graph ────────────────────

    [Fact]
    public void AutoMapGraph_EmitsMermaidAndEdgesForEveryMapping()
    {
        var source = @"
using AutoMap;
namespace MyApp
{
    public class OrderDto { public int Id { get; set; } }
    public class OrderSummary { public int Id { get; set; } }

    [Map(typeof(OrderDto))]
    [Map(typeof(OrderSummary))]
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        Assert.Empty(result.Diagnostics);
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Contains("public static class AutoMapGraph", code);
        Assert.Contains("public const string Mermaid", code);
        Assert.Contains("Order -->|ToOrderDto| OrderDto", code);
        Assert.Contains("Order -->|ToOrderSummary| OrderSummary", code);
        Assert.Contains("(\"Order\", \"OrderDto\", \"ToOrderDto\")", code);
        Assert.Contains("(\"Order\", \"OrderSummary\", \"ToOrderSummary\")", code);
    }

    [Fact]
    public void AutoMapGraph_EmptyWhenNoMappingsExist()
    {
        var source = @"
namespace MyApp
{
    public class Order { public int Id { get; set; } }
}";
        var result = RunGenerator(source);

        // No [Map]/[MapFrom] attributes anywhere → AutoMapExtensions.g.cs isn't emitted at all.
        var code = GetGeneratedSource(result, "AutoMapExtensions.g.cs");
        Assert.Equal(string.Empty, code);
    }

    private static GeneratorDriverRunResult RunGenerator(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[] { CSharpSyntaxTree.ParseText(source) },
            GetReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new AutoMapGenerator();
        var driver = CSharpGeneratorDriver
            .Create(generator)
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out _);

        return driver.GetRunResult();
    }

    /// <summary>
    /// Runs the generator, compiles the user + generated code against the full runtime, asserts
    /// there are no compile errors, and loads the resulting assembly so generated code can be executed.
    /// </summary>
    private static (GeneratorDriverRunResult Result, Assembly Assembly) RunGeneratorAndCompile(string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(
            "RunTest_" + Guid.NewGuid().ToString("N"),
            new[] { CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var driver = CSharpGeneratorDriver
            .Create(new AutoMapGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);

        using var stream = new MemoryStream();
        var emit = output.Emit(stream);
        Assert.True(emit.Success, string.Join(Environment.NewLine,
            emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

        return (driver.GetRunResult(), Assembly.Load(stream.ToArray()));
    }

    private static string? InvokeProbe(Assembly assembly, string method)
    {
        try
        {
            return assembly.GetType("MyApp.Probe")!.GetMethod(method)!.Invoke(null, null) as string;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static string GetGeneratedSource(GeneratorDriverRunResult result, string hintName)
    {
        var file = result.GeneratedTrees
            .FirstOrDefault(t => t.FilePath.EndsWith(hintName, StringComparison.OrdinalIgnoreCase));
        return file?.GetText().ToString() ?? string.Empty;
    }

    private static IEnumerable<MetadataReference> GetReferences()
    {
        var refs = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Attribute).Assembly.Location),
        };

        // Add System.Runtime
        var runtimeAssembly = Assembly.Load("System.Runtime");
        refs.Add(MetadataReference.CreateFromFile(runtimeAssembly.Location));

        return refs;
    }
}
