// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Newtonsoft.Json;
using System.Reflection;

namespace Mud.HttpUtils.Newtonsoft.Json;

/// <summary>
/// 用 Newtonsoft.Json 序列化 HTTP 内容。
/// </summary>
/// <param name="settings">序列化设置；为 <c>null</c> 时使用默认设置。</param>
/// <remarks>
/// 同时实现同步序列化接口；依赖反射，非 AOT 安全 —— AOT 场景应改用 System.Text.Json 实现。
/// </remarks>
public class NewtonsoftJsonContentSerializer(JsonSerializerSettings? settings = null) : IHttpContentSerializer, ISynchronousContentSerializer
{
    private readonly JsonSerializerSettings _settings = settings ?? new JsonSerializerSettings();

    /// <summary>
    /// 获取此序列化器使用的 <see cref="JsonSerializerSettings"/>。
    /// </summary>
    public JsonSerializerSettings Settings => _settings;

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Newtonsoft.Json uses reflection. Not AOT-compatible.")]
#endif
    public HttpContent? ToHttpContent<T>(T item, object? options = null)
    {
        if (item is null) return null;
        var json = JsonConvert.SerializeObject(item, _settings);
        return new StringContent(json, System.Text.Encoding.UTF8, "application/json");
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Newtonsoft.Json uses reflection. Not AOT-compatible.")]
#endif
    public async Task<T?> FromHttpContentAsync<T>(HttpContent content, object? options = null, CancellationToken cancellationToken = default)
    {
#if NET5_0_OR_GREATER
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
        using var stream = await content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
        using var reader = new System.IO.StreamReader(stream);
        using var jsonReader = new JsonTextReader(reader);
        var serializer = JsonSerializer.Create(_settings);
        return serializer.Deserialize<T?>(jsonReader);
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Newtonsoft.Json uses reflection. Not AOT-compatible.")]
#endif
    public string Serialize<T>(T item, object? options = null)
    {
        return JsonConvert.SerializeObject(item, _settings);
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Newtonsoft.Json uses reflection. Not AOT-compatible.")]
#endif
#if NET7_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Serialize(object, Type, options) uses runtime type dispatch via Newtonsoft.Json reflection. Not AOT-compatible.")]
#endif
    public string Serialize(object? item, Type type, object? options = null)
    {
        return JsonConvert.SerializeObject(item, type, _settings);
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Newtonsoft.Json uses reflection. Not AOT-compatible.")]
#endif
    public T? Deserialize<T>(string json, object? options = null)
    {
        return JsonConvert.DeserializeObject<T>(json, _settings);
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Newtonsoft.Json uses reflection. Not AOT-compatible.")]
#endif
    public string? GetFieldNameForProperty(PropertyInfo propertyInfo)
    {
        var attr = propertyInfo.GetCustomAttribute<JsonPropertyAttribute>();
        return attr?.PropertyName;
    }

    // ========================================================================
    // ISynchronousContentSerializer 实现
    // ========================================================================

    /// <inheritdoc/>
    /// <remarks>
    /// Newtonsoft.Json 本身是同步序列化，直接调用 <c>JsonConvert.SerializeObject</c>。
    /// </remarks>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Newtonsoft.Json uses reflection. Not AOT-compatible.")]
#endif
    public HttpContent ToHttpContentSynchronous<T>(T item)
    {
        if (item is null) return new ByteArrayContent(Array.Empty<byte>());
        var json = JsonConvert.SerializeObject(item, _settings);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        return content;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 返回 <see cref="NewtonsoftStreamingContent{T}"/>，在发送时通过同步 <c>JsonSerializer.Serialize</c> 写入请求流。
    /// </remarks>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Newtonsoft.Json uses reflection. Not AOT-compatible.")]
#endif
    public HttpContent ToStreamingHttpContent<T>(T item)
    {
        return new NewtonsoftStreamingContent<T>(item, _settings);
    }
}
