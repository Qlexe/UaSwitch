namespace UaSwitch;

/// <summary>Форк: контроль початку раннього перемикання, з жорсткішим порогом для двох літер.</summary>
internal static class EarlyLayoutPolicy
{
    public const int DefaultMinLetters = 2;
    public static int ClampMin(int n) => Math.Max(2, Math.Min(5, n));

    public static bool Accept(string current, string alternative, double currentWeight, double alternativeWeight, int currentRank)
    {
        if (current.Length != alternative.Length || current.Length < 2) return false;
        if (current.Length == 2)
        {
            // Зберігаємо поширені дволітерні слова та нормальні префікси.
            // Виняток — дуже рідкісний префікс ("gh" -> "пр"),
            // коли вага альтернативи більш ніж на два порядки вища.
            if (!current.All(char.IsLetter) || !alternative.All(char.IsLetter) || currentRank < 8000) return false;
            return alternativeWeight >= 0.35 && (currentWeight <= 1e-9 ||
                   (currentWeight < 0.25 && alternativeWeight > currentWeight * 100));
        }
        return currentWeight <= 1e-9 && alternativeWeight > 0.02;
    }
}
