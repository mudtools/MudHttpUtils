// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注参数作为多部分表单的一部分。
/// </summary>
/// <remarks>
/// 用于 multipart/form-data 请求，适用于文件上传或文件与字段混合的表单。
/// </remarks>
/// <example>
/// [Post("/api/upload")]
/// Task&lt;UploadResult&gt; UploadAsync(
///     [MultipartForm] IFormFile file,
///     [MultipartForm] string description);
/// </example>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class MultipartFormAttribute : Attribute
{
}
