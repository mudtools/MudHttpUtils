// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// AES 加密选项。
/// </summary>
/// <remarks>
/// 只需配置密钥：IV 在每次加密时随机生成并附在密文前，无需也无法配置。
/// 密钥长度由 <see cref="Validate"/> 校验，非法长度在加密前即失败。
/// </remarks>
public class AesEncryptionOptions
{
    /// <summary>
    /// 配置节的名称，用于从配置文件中读取 AES 加密配置。
    /// </summary>
    public const string SectionName = "MudHttpAesEncryption";

    private byte[]? _key;

    /// <summary>
    /// 获取或设置 AES 密钥。
    /// </summary>
    /// <remarks>长度须为 16、24 或 32 字节；读写均为副本，不暴露内部数组。</remarks>
    public byte[] Key
    {
        get => _key != null ? (byte[])_key.Clone() : Array.Empty<byte>();
        set => _key = value is null ? null : (byte[])value.Clone();
    }

    // 本类不提供 IV 配置：IV 在每次加密时随机生成，随密文一同输出。

    /// <summary>
    /// 获取或设置是否强制产出可跨运行时解密的密文格式。
    /// </summary>
    /// <value>默认 <c>false</c>。</value>
    /// <remarks>
    /// 密文以首字节版本前缀区分：GCM 信封仅在 net8.0 及以上可解密，CBC 加 HMAC 信封可在全部目标框架解密。
    /// 设为 <c>true</c> 时即使在 net8.0 及以上也强制使用 CBC 加 HMAC 信封，供对端目标框架低于 net8.0 时解密。
    /// 解密按版本前缀分派，与配置无关。
    /// </remarks>
    public bool RequireCrossRuntimePortable { get; set; }

    /// <summary>
    /// 获取或设置是否启用加密与认证密钥分离。
    /// </summary>
    /// <remarks>
    /// 默认 <c>true</c>：由主密钥派生加密与认证子密钥，CBC 路径产出可全框架解密的密钥分离信封。
    /// 设为 <c>false</c> 时退回共用主密钥的信封，两种格式均可解密。
    /// </remarks>
    public bool EnableKeySeparation { get; set; } = true;

    /// <summary>
    /// 验证选项有效性。
    /// </summary>
    /// <exception cref="InvalidOperationException">密钥未设置或长度不是 16、24、32 字节。</exception>
    public void Validate()
    {
        if (_key == null || (_key.Length != 16 && _key.Length != 24 && _key.Length != 32))
            throw new InvalidOperationException(
                $"AES Key 长度必须为 16、24 或 32 字节，当前为 {_key?.Length ?? 0} 字节。");

        // IV 在 v1.8.0 起自动随机生成，不再校验用户设置的 IV
    }

    /// <summary>
    /// 清零密钥并释放引用。
    /// </summary>
    /// <remarks>调用后本实例不可用；加密组件不会自动调用，需由调用方显式使用。</remarks>
    public void ClearSensitiveData()
    {
        SecurityHelper.ClearBytes(_key);
        _key = null;
    }
}
