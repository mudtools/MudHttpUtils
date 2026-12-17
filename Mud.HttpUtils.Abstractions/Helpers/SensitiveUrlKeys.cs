// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯用户合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 登记词表外的敏感 URL 参数名。
/// </summary>
/// <remarks>
/// 登记为进程级生效，仅影响 URL query 脱敏；JSON 消息体脱敏仍以静态词表为准。
/// 已登记的键无论遥测 URL 脱敏开关为何都强制掩码。
/// 仅登记确认为凭据的参数名，过宽的键名会造成大面积脱敏并影响排障。
/// </remarks>
public static class SensitiveUrlKeys
{
    /// <summary>登记一个进程级敏感键。</summary>
    /// <param name="name">参数名，大小写不敏感、精确匹配；空值与空白项忽略。</param>
    /// <remarks>幂等且线程安全。</remarks>
    public static void Register(string? name)
    {
        // 空白键名永不匹配真实参数，登记进进程级集合无意义 ⇒ 与批量重载共用同一过滤语义。
        if (string.IsNullOrWhiteSpace(name))
            return;

        Helpers.SensitiveUrlRedactor.RegisterExtraSensitiveKey(name);
    }

    /// <summary>批量登记进程级敏感键。</summary>
    /// <param name="names">参数名集合，可为 <c>null</c>；逐项大小写不敏感、精确匹配，空值与空白项忽略。</param>
    public static void RegisterAll(IEnumerable<string?> names)
    {
        if (names is null)
            return;

        // 逐项转发到单参重载，复用既有锁与幂等语义（两重载过滤规则一致）。
        foreach (var name in names)
        {
            Register(name);
        }
    }
}
