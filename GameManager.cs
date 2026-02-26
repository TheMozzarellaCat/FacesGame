using FacesGame.Models;

namespace FacesGame;

public sealed class GameManager
{
    private readonly List<Face> _faces =
    [
        new("alex", "Alex"),
        new("bella", "Bella"),
        new("carter", "Carter"),
        new("diana", "Diana"),
        new("ethan", "Ethan"),
        new("fiona", "Fiona"),
        new("george", "George"),
        new("hanna", "Hanna"),
        new("ivan", "Ivan"),
        new("julia", "Julia"),
        new("kevin", "Kevin"),
        new("luna", "Luna"),
        new("mason", "Mason"),
        new("nora", "Nora"),
        new("oliver", "Oliver"),
        new("paula", "Paula"),
        new("quentin", "Quentin"),
        new("rachel", "Rachel"),
        new("sam", "Sam"),
        new("tina", "Tina"),
        new("ulysses", "Ulysses"),
        new("vera", "Vera"),
        new("wyatt", "Wyatt"),
        new("zoe", "Zoe")
    ];

    private readonly Random _random = new();

    public IReadOnlyList<Face> Faces => _faces;

    public (Face hostFace, Face clientFace) GenerateAssignments()
    {
        int hostIndex = _random.Next(_faces.Count);
        int clientIndex;
        do
        {
            clientIndex = _random.Next(_faces.Count);
        } while (clientIndex == hostIndex);

        return (_faces[hostIndex], _faces[clientIndex]);
    }

    public Face? FindById(string id)
    {
        return _faces.FirstOrDefault(face => face.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }
}
