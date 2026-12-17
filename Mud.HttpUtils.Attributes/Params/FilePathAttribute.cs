// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;


/// <summary>
/// 标注参数或属性为文件路径。
/// </summary>
/// <remarks>
/// 上传场景读取文件内容作为请求体或表单数据；下载场景（方法返回 void 且存在本特性参数）写入该路径。
/// 下载可用 <see cref="Overwrite"/> 控制覆盖，并通过签名中的 <see cref="IProgress{T}"/> 参数接收进度。
/// </remarks>
/// <example>
/// [Post("/api/upload")]
/// Task&lt;UploadResult&gt; UploadAsync([FilePath] string filePath);
///
/// [Get("/api/files/{id}")]
/// Task DownloadAsync(int id, [FilePath(Overwrite = false)] string savePath);
/// </example>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, AllowMultiple = false)]
public sealed class FilePathAttribute : Attribute
{
    /// <summary>
    /// 获取或设置读取文件时的缓冲区大小（字节）。
    /// </summary>
    /// <value>默认为 81920 字节（80KB）。</value>
    public int BufferSize { get; set; } = 81920;

    /// <summary>
    /// 获取或设置下载时是否覆盖已存在的文件。
    /// </summary>
    /// <value>默认为 true，表示覆盖已存在的文件。设为 false 时，若文件已存在将抛出 IOException。</value>
    public bool Overwrite { get; set; } = true;
}
