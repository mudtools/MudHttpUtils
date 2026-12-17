namespace Mud.HttpUtils;

/// <summary>保存按名称注册的客户端工厂委托。</summary>
/// <remarks>
/// 仅供 DI 内部配置；含委托属性，无法从 <see cref="Microsoft.Extensions.Configuration.IConfiguration"/> 绑定。
/// </remarks>
public sealed class EnhancedHttpClientFactoryOptions
{
    /// <summary>
    /// 获取按客户端名称索引的工厂委托字典。
    /// 键为客户端名称，值为创建 <see cref="IEnhancedHttpClient"/> 实例的工厂委托。
    /// </summary>
    public Dictionary<string, Func<IServiceProvider, IEnhancedHttpClient>> ClientFactories { get; } = new(StringComparer.Ordinal);
}
