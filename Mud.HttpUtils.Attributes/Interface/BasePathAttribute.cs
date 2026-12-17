// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注接口所有方法共用的路径前缀。
/// </summary>
/// <remarks>
/// 前缀可含占位符，其值由接口级路径参数或方法参数提供。
/// URL 拼装顺序为基地址 + 基础路径 + 方法路径；方法路径以 / 开头时忽略基础路径，为绝对 URL 时忽略前两者。
/// </remarks>
/// <example>
/// [HttpClientApi]
/// [BasePath("api/v1")]
/// public interface IUserApi
/// {
///     [Get("users/{id}")] Task&lt;User&gt; GetUserAsync([Path] int id);
/// }
/// </example>
[AttributeUsage(AttributeTargets.Interface, AllowMultiple = false)]
public sealed class BasePathAttribute : Attribute
{
    /// <summary>
    /// 初始化 <see cref="BasePathAttribute"/> 类的新实例。
    /// </summary>
    /// <param name="path">基础路径前缀，可以包含占位符（如 {tenantId}）。</param>
    public BasePathAttribute(string path)
    {
        Path = path ?? throw new ArgumentNullException(nameof(path));
    }

    /// <summary>
    /// 获取基础路径前缀。
    /// </summary>
    public string Path { get; }
}
