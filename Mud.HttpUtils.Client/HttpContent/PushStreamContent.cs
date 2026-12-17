// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.IO;

namespace Mud.HttpUtils;

/// <summary>把回调直接写入目标流的内容体。</summary>
/// <remarks>序列化器直接写入网络流，不做中间缓冲，适合大文件上传与流式请求体；回调在序列化时同步执行。</remarks>
public sealed class PushStreamContent : System.Net.Http.HttpContent
{
    private readonly Action<Stream> _onStreamAvailable;
    private readonly string _mediaType;

    /// <summary>创建推送流内容。</summary>
    /// <param name="onStreamAvailable">目标流可用时调用的写入回调。</param>
    /// <param name="mediaType">Content-Type 媒体类型。</param>
    public PushStreamContent(Action<Stream> onStreamAvailable, string mediaType = "application/json")
    {
        _onStreamAvailable = onStreamAvailable ?? throw new ArgumentNullException(nameof(onStreamAvailable));
        _mediaType = mediaType;
        Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
    }

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
    {
        _onStreamAvailable(stream);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = -1;
        return false;
    }
}
