namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Порт файлового переноса документа между устройствами. Ядро не знает ни о
/// путях, ни о системных диалогах: оболочка реализует порт средствами
/// платформы и передаёт содержимое файла строкой.
/// </summary>
/// <remarks>
/// Порты асинхронные, потому что диалоги платформы асинхронные. Отмена в любом
/// из методов не меняет данные пользователя.
/// </remarks>
public interface DocumentFileGateway
{
    /// <summary>
    /// Сохранить <paramref name="contents"/> в файл под предложенным именем
    /// <paramref name="suggestedName"/>. Возвращает false, если пользователь
    /// отменил сохранение.
    /// </summary>
    Task<bool> SaveAsync(string contents, string suggestedName);

    /// <summary>
    /// Прочитать файл, выбранный пользователем. Возвращает null, если выбор
    /// отменён.
    /// </summary>
    Task<string?> PickAsync();
}
