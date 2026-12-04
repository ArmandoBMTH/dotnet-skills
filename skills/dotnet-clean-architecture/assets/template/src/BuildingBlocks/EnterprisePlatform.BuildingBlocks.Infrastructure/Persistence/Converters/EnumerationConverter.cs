using EnterprisePlatform.SharedKernel.Primitives;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Persistence.Converters;

/// <summary>
/// Stores an <see cref="Enumeration{TEnumeration}"/> by its identifier.
/// </summary>
/// <typeparam name="TEnumeration">The enumeration.</typeparam>
public sealed class EnumerationConverter<TEnumeration>() : ValueConverter<TEnumeration, int>(
    value => value.Id,
    id => FromId(id))
    where TEnumeration : Enumeration<TEnumeration>
{
    private static TEnumeration FromId(int id) =>
        Enumeration.TryFromId(id, out TEnumeration? value)
            ? value
            : throw new InvalidOperationException($"{id} is not a value of {typeof(TEnumeration).Name}.");
}
