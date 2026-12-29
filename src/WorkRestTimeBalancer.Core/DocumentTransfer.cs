namespace WorkRestTimeBalancer.Core;

/// <summary>Итог экспорта. Отмена ничего не меняет и не пишет событий.</summary>
public abstract record ExportOutcome;

/// <summary>Файл записан на диск.</summary>
public sealed record ExportSaved : ExportOutcome;

/// <summary>Пользователь закрыл диалог сохранения, ничего не произошло.</summary>
public sealed record ExportCancelled : ExportOutcome;

/// <summary>
/// Итог выбора файла для импорта. Только <see cref="ImportRead"/> даёт документ,
/// который можно применить; остальные варианты текущие данные не меняют.
/// </summary>
public abstract record ImportOutcome;

/// <summary>Пользователь закрыл диалог выбора файла.</summary>
public sealed record ImportCancelled : ImportOutcome;

/// <summary>
/// Файл выбран и разобран, но к текущим данным ещё ничего не применено:
/// оболочка спрашивает подтверждение и только потом зовёт
/// <see cref="DocumentTransfer.ApplyImport"/>.
/// </summary>
public sealed record ImportRead(PersistedDocument Document) : ImportOutcome;

/// <summary>
/// Файл не подошёл: чужая версия формата или повреждение. Текущие данные не
/// тронуты.
/// </summary>
public sealed record ImportRejected(DocumentRejection Rejection, string Message) : ImportOutcome;

/// <summary>
/// Перенос документа между устройствами: единственное место, где решается, что
/// попадает в файл экспорта и что применяется из файла импорта.
/// </summary>
/// <remarks>
/// Экспорт кладёт в файл только настройки и журнал событий — это и есть предмет
/// переноса по спецификации; состояние текущего рабочего дня остаётся на
/// устройстве. Импорт читает файл целиком и применяет из него те же настройки и
/// журнал, не трогая идущий рабочий день.
/// </remarks>
public sealed class DocumentTransfer
{
    /// <summary>Имя файла, которое диалог сохранения предлагает по умолчанию.</summary>
    public const string FileName = "work-rest-backup.json";

    public DocumentTransfer(WorkDayEngine engine, DocumentFileGateway gateway)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(gateway);
        Engine = engine;
        Gateway = gateway;
    }

    public WorkDayEngine Engine { get; }

    public DocumentFileGateway Gateway { get; }

    /// <summary>
    /// Сохранить настройки и журнал событий в файл.
    /// </summary>
    /// <remarks>
    /// Событие экспорта пишется в журнал устройства только после того, как файл
    /// действительно сохранён: отменённое сохранение не оставляет следа.
    /// </remarks>
    public async Task<ExportOutcome> ExportAsync(DateTime now)
    {
        var document = Engine.Document().WithDay(null);
        var saved = await Gateway.SaveAsync(document.ToJsonString(), FileName).ConfigureAwait(false);
        if (!saved)
        {
            return new ExportCancelled();
        }

        Engine.RecordExport(now);
        return new ExportSaved();
    }

    /// <summary>
    /// Прочитать файл, выбранный пользователем, и проверить его.
    /// </summary>
    /// <remarks>
    /// Ничего не применяет: оболочка показывает подтверждение и лишь после него
    /// вызывает <see cref="ApplyImport"/>. Чужой формат, повреждение и настройки
    /// вне пользовательских диапазонов возвращаются отказом с понятным
    /// сообщением, текущие данные при этом не меняются.
    /// </remarks>
    public async Task<ImportOutcome> SelectImportAsync()
    {
        var payload = await Gateway.PickAsync().ConfigureAwait(false);
        if (payload is null)
        {
            return new ImportCancelled();
        }

        PersistedDocument document;
        try
        {
            document = PersistedDocument.FromJsonString(payload);
        }
        catch (DocumentFormatException error)
        {
            return new ImportRejected(error.Reason, error.Message);
        }

        var violation = SettingsValidation.Violation(document.Settings);
        if (violation is not null)
        {
            return new ImportRejected(
                DocumentRejection.InvalidSettings,
                "файл содержит недопустимые настройки: " +
                SettingsValidation.ViolationText(violation.Value));
        }

        return new ImportRead(document);
    }

    /// <summary>
    /// Применить импортированный документ: настройки и журнал заменяются,
    /// идущий рабочий день, идущий отдых и показанное предложение остаются.
    /// Вызывается только после явного подтверждения пользователя.
    /// </summary>
    public WorkDayCommandResult ApplyImport(DateTime now, PersistedDocument imported) =>
        Engine.ApplyImportedDocument(now, imported);
}
