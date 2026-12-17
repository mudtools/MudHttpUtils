// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 在响应拦截管道中提供响应缓存读写能力。
/// </summary>
/// <remarks>
/// 同时暴露 <see cref="IHttpResponseInterceptor"/> 与 <see cref="IHttpResponseCache"/>；实现须线程安全并自行约束内存占用，敏感响应不应明文缓存。
/// </remarks>
/// <example>
/// <code>
/// if (cacheInterceptor.TryGet(cacheKey, out string? cached))
/// {
///     return cached;
/// }
///
/// cacheInterceptor.Set(cacheKey, response, TimeSpan.FromMinutes(5));
/// </code>
/// </example>
/// <seealso cref="IHttpResponseInterceptor"/>
/// <seealso cref="IHttpResponseCache"/>
public interface ICacheResponseInterceptor : IHttpResponseInterceptor, IHttpResponseCache
{
}
