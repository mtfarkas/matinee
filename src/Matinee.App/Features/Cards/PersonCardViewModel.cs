using CommunityToolkit.Mvvm.Input;
using Matinee.Core;

namespace Matinee.App.Features.Cards;

/// <summary>One person in a details page's cast and crew row: photo, name, and the character or jobs underneath.
/// Clicking opens the person's titles.</summary>
public sealed partial class PersonCardViewModel(Person person, Action<Person> open)
{
    public Person Person { get; } = person;
    public string Name => Person.Name;
    public string? Role => Person.Role;
    public ImageRef? Photo => Person.Photo;

    [RelayCommand]
    private void Open() => open(Person);
}
