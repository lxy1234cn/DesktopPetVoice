using DesktopPetVoice.Interop;

namespace DesktopPetVoice.Services;

/// <summary>
/// 纯状态机：判断右 Ctrl 的两次干净单击是否构成双击。
/// 单击必须单独按住右 Ctrl、期间没有其他键、按住不超过 400ms；第二次按下距第一次松开不超过 250ms。
/// </summary>
public sealed class RightCtrlDoubleTapDetector
{
    public const long DoubleTapIntervalMs = 250;
    public const long MaxTapDurationMs = 400;

    private readonly HashSet<uint> _otherKeysDown = new();
    private bool _rightCtrlDown;
    private long _rightCtrlDownAt;
    private bool _otherKeyDuringHold;
    private bool _thisTapIsSecond;
    private long? _firstTapReleasedAt;

    public bool KeyDown(uint vkCode, bool isExtended, long nowMs)
    {
        if (IsRightControl(vkCode, isExtended))
        {
            if (_rightCtrlDown) return false;

            _rightCtrlDown = true;
            _rightCtrlDownAt = nowMs;
            _otherKeyDuringHold = _otherKeysDown.Count > 0;
            _thisTapIsSecond = _firstTapReleasedAt.HasValue
                && nowMs - _firstTapReleasedAt.Value <= DoubleTapIntervalMs;
            return false;
        }

        // 任何其它按键（包括左 Ctrl）都会打断等待中的双击。
        _firstTapReleasedAt = null;
        _otherKeysDown.Add(vkCode);
        if (_rightCtrlDown) _otherKeyDuringHold = true;
        return false;
    }

    public bool KeyUp(uint vkCode, bool isExtended, long nowMs)
    {
        if (IsRightControl(vkCode, isExtended))
        {
            if (!_rightCtrlDown) return false;

            var clean = !_otherKeyDuringHold && nowMs - _rightCtrlDownAt <= MaxTapDurationMs;
            var wasSecond = _thisTapIsSecond;
            _rightCtrlDown = false;
            _otherKeyDuringHold = false;
            _thisTapIsSecond = false;

            if (!clean)
            {
                _firstTapReleasedAt = null;
                return false;
            }

            if (wasSecond)
            {
                _firstTapReleasedAt = null;
                return true;
            }

            _firstTapReleasedAt = nowMs;
            return false;
        }

        _otherKeysDown.Remove(vkCode);
        return false;
    }

    public static bool IsRightControl(uint vkCode, bool isExtended)
    {
        return vkCode == NativeMethods.VK_RCONTROL || (vkCode == 0x11 && isExtended);
    }
}
