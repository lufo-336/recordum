namespace Recordum.Presentation.Services;

/// <summary>Le scritture che partono da un cambio di proprietà, in fila: due scelte veloci si salvano nell'ordine in cui
/// sono state fatte, e vince l'ultima. Una scrittura fallita non ferma le successive: lo dice a <c>failed</c>, perché chi
/// ha scelto non può credere che la scelta sia salvata.</summary>
internal sealed class SequentialWrites(Action<bool> failed)
{
    /// <summary>L'ultima scrittura partita: una proprietà non si può attendere, chi la cambia sì.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    public void Enqueue(Func<Task> write)
    {
        Pending = After(Pending);

        async Task After(Task previous)
        {
            await previous.ConfigureAwait(true);
            try
            {
                await write().ConfigureAwait(true);
                failed(false);
            }
#pragma warning disable CA1031 // qualunque guasto vuol dire la stessa cosa per chi guarda la pagina: non è stato salvato
            catch (Exception)
#pragma warning restore CA1031
            {
                failed(true);
            }
        }
    }
}
