namespace Recordum.Presentation.Bootstrap;

/// <summary>Un passo di avvio che una shell aggiunge dopo le migrazioni. Serve a ciò che
/// <c>Recordum.Presentation</c> non può nominare: gli attivatori dei plugin first-party
/// (<c>IChartEngineActivator</c>, <c>IExportEngineActivator</c>: il secondo porta QuestPDF). La shell registra i suoi
/// (<c>services.AddSingleton&lt;IStartupStep, …&gt;()</c>: <c>FirstPartyEnginesStep</c> sul computer) e
/// <see cref="CoreInitializer"/> li esegue in ordine di registrazione. Un passo che fallisce ferma l'avvio: chi può farne a
/// meno se lo gestisce da sé. Nessuna registrazione = nessun passo, che è il caso del telefono.</summary>
public interface IStartupStep
{
    Task RunAsync(CancellationToken ct = default);
}
