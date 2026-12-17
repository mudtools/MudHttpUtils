// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>校验 HTTP 头值是否可安全发送。</summary>
/// <remarks>
/// 拒绝全部 C0 控制字符（U+0000-U+001F）与 DEL（U+007F），仅保留 HTAB；null 与空串视为合法。
/// 无 TFM 分支，各目标框架行为一致；netstandard2.0 等不校验头值的平台依赖本类拦截头部注入。
/// </remarks>
public static class HttpHeaderValueValidator
{
    /// <summary>校验指定 HTTP 头值或头名是否合法。</summary>
    /// <param name="value">要校验的头值或头名。</param>
    /// <returns>合法返回 <c>true</c>（含 null / 空白）；含控制字符或 DEL 返回 <c>false</c>。</returns>
    /// <remarks>HTAB（<c>\t</c>）视为合法，与 RFC 7230 一致。</remarks>
    public static bool IsValid(string? value)
    {
        if (value is null || value.Length == 0)
            return true;

        // 逐字符核对，避免分配 char[]。
        foreach (var c in value)
        {
            if ((c < 0x20 && c != '\t') || c == 0x7F)
                return false;
        }

        return true;
    }
}