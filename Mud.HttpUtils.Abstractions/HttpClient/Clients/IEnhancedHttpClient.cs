// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 定义整合 JSON、XML 与加密能力的增强型 HTTP 客户端。
/// </summary>
/// <remarks>
/// 组合 <see cref="IBaseHttpClient"/>、<see cref="IJsonHttpClient"/>、<see cref="IXmlHttpClient"/> 与 <see cref="IEncryptableHttpClient"/> 的全部能力。实例通常由 DI 容器注入，线程安全性由具体实现约定。
/// </remarks>
/// <example>
/// <code>
/// public sealed class OrderService
/// {
///     private readonly IEnhancedHttpClient _httpClient;
///     public OrderService(IEnhancedHttpClient httpClient) => _httpClient = httpClient;
///     public Task&lt;Order?&gt; GetOrderAsync(int id) => _httpClient.GetAsync&lt;Order&gt;($"/api/orders/{id}");
/// }
/// </code>
/// </example>
/// <seealso cref="IBaseHttpClient"/>
/// <seealso cref="IJsonHttpClient"/>
/// <seealso cref="IXmlHttpClient"/>
/// <seealso cref="IEncryptableHttpClient"/>
public interface IEnhancedHttpClient : IBaseHttpClient, IJsonHttpClient, IXmlHttpClient, IEncryptableHttpClient
{
    /// <summary>
    /// 创建带新基地址的客户端副本。
    /// </summary>
    /// <param name="baseAddress">新的基地址字符串，必须是有效的绝对 URI。</param>
    /// <returns>配置了新基地址的 <see cref="IEnhancedHttpClient"/> 实例。</returns>
    /// <exception cref="ArgumentException"><paramref name="baseAddress"/> 为 null、空字符串或无效的 URI 格式。</exception>
    /// <remarks>
    /// 返回新实例，原实例不受影响；新实例继承原实例的超时与默认请求头。
    /// </remarks>
    /// <example>
    /// <code>
    /// var stagingClient = _httpClient.WithBaseAddress("https://staging-api.example.com");
    /// </code>
    /// </example>
    IEnhancedHttpClient WithBaseAddress(string baseAddress);

    /// <summary>
    /// 创建带新基地址的客户端副本。
    /// </summary>
    /// <param name="baseAddress">新的基地址 <see cref="Uri"/>。</param>
    /// <returns>配置了新基地址的 <see cref="IEnhancedHttpClient"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseAddress"/> 为 null。</exception>
    /// <remarks>
    /// <para>此方法创建一个新的客户端实例，其基地址设置为指定值。原始客户端不受影响。</para>
    /// <para>新客户端会继承原始客户端的超时设置和默认请求头。</para>
    /// </remarks>
    IEnhancedHttpClient WithBaseAddress(Uri baseAddress);

    /// <summary>
    /// 获取当前客户端的基地址。
    /// </summary>
    /// <value>客户端的基地址 <see cref="Uri"/>，如果未设置则为 null。</value>
    /// <remarks>
    /// 此属性反映创建客户端时配置的基地址，或通过 <see cref="WithBaseAddress(string)"/> 
    /// 或 <see cref="WithBaseAddress(Uri)"/> 设置的新基地址。
    /// </remarks>
    Uri? BaseAddress { get; }
}
