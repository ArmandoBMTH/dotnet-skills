using FluentValidation;
using Microsoft.AspNetCore.Components.Forms;
using MyApp.Validation.Blazor;

namespace MyApp.Validation.Tests;

public sealed class EditContextValidationTests
{
    [Fact]
    public void ValidateModel_InvalidNestedField_AddsMessageToTheOwningObject()
    {
        CustomerForm form = new() { Name = "", Addresses = [new AddressForm { Street = "Main 1" }, new AddressForm { Street = "" }] };
        EditContext editContext = new(form);
        ValidationMessageStore store = new(editContext);

        EditContextValidation.ValidateModel(editContext, store, new CustomerFormValidator());

        Assert.Single(editContext.GetValidationMessages(new FieldIdentifier(form, nameof(CustomerForm.Name))));
        Assert.Single(editContext.GetValidationMessages(new FieldIdentifier(form.Addresses[1], nameof(AddressForm.Street))));
        Assert.Empty(editContext.GetValidationMessages(new FieldIdentifier(form.Addresses[0], nameof(AddressForm.Street))));
    }

    [Fact]
    public void ApplyServerErrors_JsonPaths_ShowsMessagesNextToTheFields()
    {
        CustomerForm form = new() { Name = "Taken", Addresses = [new AddressForm { Street = "Main 1" }] };
        EditContext editContext = new(form);
        ValidationMessageStore store = new(editContext);
        Dictionary<string, string[]> errors = new()
        {
            ["name"] = ["The name is already in use."],
            ["addresses[0].street"] = ["The street is not deliverable."],
            ["unknownField"] = ["A form-level error."],
        };

        EditContextValidation.ApplyServerErrors(editContext, store, errors);

        Assert.Equal(["The name is already in use."], editContext.GetValidationMessages(new FieldIdentifier(form, nameof(CustomerForm.Name))));
        Assert.Single(editContext.GetValidationMessages(new FieldIdentifier(form.Addresses[0], nameof(AddressForm.Street))));
        Assert.Equal(3, editContext.GetValidationMessages().Count());
    }

    [Fact]
    public void ApplyServerErrors_UnresolvablePaths_FallBackToFormLevel()
    {
        AmbiguousForm form = new();
        EditContext editContext = new(form);
        ValidationMessageStore store = new(editContext);
        Dictionary<string, string[]> errors = new()
        {
            ["value"] = ["Two properties differ only by case."],
            ["items.item.email"] = ["The list indexer is not a field."],
        };

        EditContextValidation.ApplyServerErrors(editContext, store, errors);

        Assert.Equal(2, editContext.GetValidationMessages(new FieldIdentifier(form, string.Empty)).Count());
    }

    [Fact]
    public void ApplyServerErrors_PropertyHiddenInDerivedType_UsesTheDerivedProperty()
    {
        DerivedForm form = new() { Name = "Visible" };
        EditContext editContext = new(form);
        ValidationMessageStore store = new(editContext);

        EditContextValidation.ApplyServerErrors(editContext, store, new Dictionary<string, string[]> { ["name"] = ["Taken."] });

        Assert.Single(editContext.GetValidationMessages(new FieldIdentifier(form, nameof(DerivedForm.Name))));
    }

    private class BaseForm
    {
        public int Name { get; set; }
    }

    private sealed class DerivedForm : BaseForm
    {
        public new string Name { get; set; } = string.Empty;
    }

    private sealed class AmbiguousForm
    {
        public string Value { get; set; } = string.Empty;

        public string VALUE { get; set; } = string.Empty;

        public List<string> Items { get; set; } = ["a"];
    }

    private sealed class CustomerForm
    {
        public string Name { get; set; } = string.Empty;

        public List<AddressForm> Addresses { get; set; } = [];
    }

    private sealed class AddressForm
    {
        public string Street { get; set; } = string.Empty;
    }

    private sealed class CustomerFormValidator : AbstractValidator<CustomerForm>
    {
        public CustomerFormValidator()
        {
            RuleFor(form => form.Name).SingleLineText(maxLength: 100);
            RuleForEach(form => form.Addresses).ChildRules(address => address.RuleFor(item => item.Street).SingleLineText(maxLength: 200));
        }
    }
}
