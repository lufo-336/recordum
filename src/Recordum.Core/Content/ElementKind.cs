namespace Recordum.Core.Content;

/// <summary>Che cosa si registra con un elemento. I nomi sono quelli salvati.</summary>
public enum ElementKind
{
    /// <summary>Quanto è durato: scritto o cronometrato.</summary>
    Time,
    /// <summary>Un numero, con o senza unità: scritto o contato.</summary>
    Quantity,
    /// <summary>Un punto su una scala.</summary>
    Rating,
    Text,
    /// <summary>«Da quanto va avanti»: un orologio che non si ferma. Sta da solo.</summary>
    Elapsed,
}
