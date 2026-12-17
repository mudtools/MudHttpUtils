// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 为支持异步 I/O 的令牌缓存补充读穿透与写穿透能力。
/// </summary>
/// <typeparam name="T">缓存值类型。</typeparam>
/// <remarks>
/// 管理器在异步刷新路径上探测本接口，命中则直达底层存储，未命中则回退同步成员。实现必须同时实现 <see cref="ITokenCache{T}"/> 的同步成员；同步内存缓存无需实现本接口。
/// </remarks>
public interface IAsyncTokenCache<T> : ITokenCache<T> where T : class
{
    /// <summary>
    /// 异步读取指定键的缓存值（读穿透）。返回 null 表示未命中。
    /// </summary>
    /// <param name="key">缓存键。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>命中则返回缓存值；未命中返回 null。</returns>
    ValueTask<T?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// 异步写入指定键的缓存值（写穿透）。value 为 null 表示失效（移除）语义。
    /// </summary>
    /// <param name="key">缓存键。</param>
    /// <param name="value">缓存值；null = 失效。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    ValueTask SetAsync(string key, T? value, CancellationToken cancellationToken = default);

    /// <summary>
    /// 异步移除指定键的缓存值。返回被移除的值；不存在返回 null。
    /// </summary>
    /// <param name="key">缓存键。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>被移除的缓存值；不存在则 null。</returns>
    ValueTask<T?> RemoveAsync(string key, CancellationToken cancellationToken = default);
}
