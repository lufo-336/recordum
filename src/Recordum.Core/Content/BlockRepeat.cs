namespace Recordum.Core.Content;

/// <summary>Quante volte si fa un blocco in una registrazione.</summary>
public enum BlockRepeat
{
    Once,
    /// <summary>Quante ne vengono: si aggiunge un giro alla volta.</summary>
    Free,
    /// <summary>Di solito un certo numero, che si trova già pronto.</summary>
    Usual,
}
