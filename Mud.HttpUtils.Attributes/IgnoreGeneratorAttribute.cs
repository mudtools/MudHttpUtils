// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注接口或方法跳过源代码生成。
/// </summary>
/// <remarks>
/// 方法级：不生成该方法实现，同接口其他方法照常生成。
/// 接口级：生成器完全不介入该接口（不生成实现、注册与诊断），需由使用方自行实现并注册。
/// 仅可用于接口与方法，标注在其他成员上产生编译错误 CS0592。
/// </remarks>
/// <example>
/// [HttpClientApi]
/// public interface IUserApi
/// {
///     [Get("/api/users/{id}")] Task&lt;User&gt; GetUserAsync(int id);
///
///     [IgnoreGenerator] Task&lt;User&gt; GetCustomUserAsync(int id);
/// }
/// </example>
[AttributeUsage(AttributeTargets.Interface | AttributeTargets.Method, AllowMultiple = false)]
public sealed class IgnoreGeneratorAttribute : Attribute
{
}
