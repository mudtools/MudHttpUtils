// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 定义将表单数据转换为 HTTP 内容的方式。
/// </summary>
/// <remarks>
/// 实现须保证返回的 <see cref="HttpContent"/> 携带正确的 Content-Type；不支持进度报告的实现可忽略进度参数。
/// </remarks>
/// <example>
/// <code>
/// sealed class OrderForm(Dictionary&lt;string, string&gt; fields) : IFormContent
/// {
///     public HttpContent ToHttpContent() => new FormUrlEncodedContent(fields);
///     public Task&lt;HttpContent&gt; ToHttpContentAsync(IProgress&lt;long&gt;? progress = null, CancellationToken ct = default)
///         => Task.FromResult(ToHttpContent());
/// }
/// </code>
/// </example>
/// <seealso cref="HttpContent"/>
public interface IFormContent
{
    /// <summary>
    /// 将表单数据转换为 HTTP 内容对象（同步方法）。
    /// </summary>
    /// <returns>表示表单数据的 <see cref="HttpContent"/> 实例。</returns>
    /// <remarks>
    /// 大表单或需要进度反馈时请改用 <see cref="ToHttpContentAsync"/>。
    /// </remarks>
    /// <exception cref="System.InvalidOperationException">表单数据无法转换时抛出。</exception>
    HttpContent ToHttpContent();

    /// <summary>
    /// 将表单数据异步转换为 HTTP 内容对象并报告进度。
    /// </summary>
    /// <param name="progress">可选的进度报告器，以字节为单位。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>表示表单数据的 <see cref="HttpContent"/> 的异步任务。</returns>
    /// <remarks>
    /// progress 可为 null；取消时须抛 <see cref="OperationCanceledException"/>。
    /// </remarks>
    /// <exception cref="System.OperationCanceledException">操作被取消时抛出。</exception>
    /// <exception cref="System.InvalidOperationException">表单数据无法转换时抛出。</exception>
    /// <example>
    /// <code>
    /// var progress = new Progress&lt;long&gt;(bytes =&gt; Console.WriteLine($"已上传 {bytes} 字节"));
    /// var content = await formContent.ToHttpContentAsync(progress, cancellationToken);
    /// </code>
    /// </example>
    Task<HttpContent> ToHttpContentAsync(IProgress<long>? progress = null, CancellationToken cancellationToken = default);
}
