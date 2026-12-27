using Microsoft.Extensions.Configuration;
using Nullref.Docuparse.Models;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Application.Services;

/// <summary>Chunk 68a: the resume's address becomes a suggested home city / state / ZIP (US only, each field on its own), and the street address is never read.</summary>
public class ResumeAddressMappingTests
{
    /// <summary>An address whose street getter explodes: the mapper must never read it.</summary>
    private sealed class FakeParser(AddressItem address) : IResumeDocumentParser
    {
        public IReadOnlyList<string> SupportedExtensions => ["txt"];

        public bool CanParse(string extension) => true;

        public ResumeStandardItem Parse(byte[] fileBytes, string extension, ParseParameter parameter)
            => new() { PersonalData = new ContactItem { GivenName = "Dana", FamilyName = "Reyes", Address = address } };

        public ResumeStandardItem ParseFile(string path, ParseParameter parameter) => Parse([], "txt", parameter);
    }

    private static AddressItem Address(string? country = null, string? region = "OR", string? city = "Gresham", string? zip = "97030")
        => new() { StreetAddress = "123 Secret Street", Country = country, Region = region, Municipality = city, PostalCode = zip };

    private static ResumeParsingService Parsing(AddressItem address) => new(new FakeParser(address), NullLogger<ResumeParsingService>.Instance);

    private static ResumeCaptureParser Capture(AddressItem address)
        => new(new FakeParser(address), new ConfigurationBuilder().Build(), NullLogger<ResumeCaptureParser>.Instance);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("US")]
    [InlineData("USA")]
    [InlineData("United States")]
    [InlineData("U.S.A.")]
    public async Task AUsAddress_IsMapped_AndTheStreetIsNotPartOfTheResult(string? country)
    {
        var result = await Parsing(Address(country)).Parse([1], "txt");

        Assert.Equal("Gresham", result!.HomeCity);
        Assert.Equal("OR", result.HomeState);
        Assert.Equal("97030", result.HomePostalCode);
        Assert.DoesNotContain(typeof(ParsedResumeFieldsModel).GetProperties(), x => x.Name.Contains("Street"));
        Assert.DoesNotContain("Secret", System.Text.Json.JsonSerializer.Serialize(result));
    }

    [Theory]
    [InlineData("Canada")]
    [InlineData("CA")]
    [InlineData("India")]
    public async Task ANonUsCountry_IsIgnored(string country)
    {
        var result = await Parsing(Address(country, region: "ON", city: "Toronto", zip: "97030")).Parse([1], "txt");

        Assert.Null(result!.HomeCity);
        Assert.Null(result.HomeState);
        Assert.Null(result.HomePostalCode);
        Assert.Equal("Dana", result.FirstName);
    }

    [Theory]
    [InlineData("Oregon", "OR")]
    [InlineData("oregon", "OR")]
    [InlineData("or", "OR")]
    [InlineData("District of Columbia", "DC")]
    public async Task AFullStateNameOrACode_BecomesACode(string region, string expected)
        => Assert.Equal(expected, (await Parsing(Address(region: region)).Parse([1], "txt"))!.HomeState);

    [Fact]
    public async Task EachFieldIsIndependent_ABadStateDoesNotDropTheCityOrTheZip()
    {
        var result = await Parsing(Address(region: "Narnia", zip: "abc12", city: "Gresham")).Parse([1], "txt");

        Assert.Equal("Gresham", result!.HomeCity);
        Assert.Null(result.HomeState);
        Assert.Null(result.HomePostalCode);

        var zipOnly = await Parsing(Address(region: null, city: null, zip: "97030-1234")).Parse([1], "txt");
        Assert.Equal("97030-1234", zipOnly!.HomePostalCode);
        Assert.Null(zipOnly.HomeCity);
    }

    [Fact]
    public async Task ACityOver100Characters_IsDropped()
        => Assert.Null((await Parsing(Address(city: new string('x', 101))).Parse([1], "txt"))!.HomeCity);

    [Fact]
    public async Task TheCaptureParser_MapsTheSameWay()
    {
        var result = await Capture(Address(region: "Oregon")).Parse([1], "txt");

        Assert.Equal("Gresham", result!.HomeCity);
        Assert.Equal("OR", result.HomeState);
        Assert.Equal("97030", result.HomePostalCode);

        var foreign = await Capture(Address("Canada")).Parse([1], "txt");
        Assert.Null(foreign!.HomeCity);
    }
}
