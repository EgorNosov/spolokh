namespace Settlement.Simulation.World;

/// <summary>Given names in the genitive, for "криниця Остапа".</summary>
public static class NameForms
{
    /// <summary>Names whose stem changes: the rules below would get them wrong.</summary>
    private static string? Odd(string name) => name switch
    {
        "Кремінь" => "Кременя",
        "Явір" => "Явора",
        "Осокір" => "Осокора",
        "Хміль" => "Хмеля",
        "Папороть" => "Папороті",
        "Ґудрун" => name, // a woman's name on a consonant does not change
        _ => null,
    };

    public static string Genitive(string name)
    {
        if (name.Length < 2 || Odd(name) is { } odd) return name.Length < 2 ? name : Odd(name)!;
        var stem = name[..^1];
        return name[^1] switch
        {
            'а' => stem + (stem[^1] is 'ж' or 'ч' or 'ш' or 'щ' ? "і" : "и"),
            'я' => stem + (stem[^1] is 'і' or 'а' or 'о' or 'е' ? "ї" : "і"),
            'о' => stem + "а",
            'й' or 'ь' => stem + "я",
            'и' or 'і' or 'у' or 'е' or 'ю' or 'є' or 'ї' => name,
            _ => name + "а",
        };
    }
}
