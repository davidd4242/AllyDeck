using System.Numerics;
using HaloDeck.Core.Models;

namespace HaloDeck.App.Native;

internal enum GamepadCommand { Console, Qam, Insert, Osd, Mouse }

internal sealed class GamepadChordArbiter
{
    internal readonly record struct Binding(GamepadCommand Command, XInputButtons Mask);
    internal readonly record struct Decision(GamepadCommand? Command, XInputButtons Deferred, XInputButtons Released);

    private XInputButtons _pending;
    private bool _claimed;

    internal static Binding[] ReadBindings(AppSettings settings) =>
    [
        Read(GamepadCommand.Console, settings.ConsoleGamepadCombo),
        Read(GamepadCommand.Qam, settings.QamGamepadCombo),
        Read(GamepadCommand.Insert, settings.InsertGamepadCombo),
        Read(GamepadCommand.Osd, settings.OsdGamepadCombo),
        Read(GamepadCommand.Mouse, settings.MouseModeGamepadCombo)
    ];

    private static Binding Read(GamepadCommand command, GamepadComboBinding? binding)
        => new(command, XInputInterop.CombineMask(binding?.Buttons ?? []));

    internal static bool IsValidMask(XInputButtons mask)
        => BitOperations.PopCount((uint)mask) >= 2 && (mask & ~XInputInterop.KnownNonGuideButtonsMask) == 0;

    internal static void ValidateChanges(AppSettings previous, AppSettings next)
    {
        var updated = ReadBindings(next);
        GamepadComboBinding?[] previousBindings =
            [previous.ConsoleGamepadCombo, previous.QamGamepadCombo, previous.InsertGamepadCombo, previous.OsdGamepadCombo, previous.MouseModeGamepadCombo];
        GamepadComboBinding?[] updatedBindings =
            [next.ConsoleGamepadCombo, next.QamGamepadCombo, next.InsertGamepadCombo, next.OsdGamepadCombo, next.MouseModeGamepadCombo];

        var changed = new bool[updated.Length];
        for (int i = 0; i < updated.Length; i++)
        {
            var nextButtons = updatedBindings[i]?.Buttons ?? [];
            changed[i] = !nextButtons.SequenceEqual(previousBindings[i]?.Buttons ?? []);
            if (!changed[i] || nextButtons.Count == 0) continue;
            if (!IsValidMask(updated[i].Mask) || nextButtons.Count != BitOperations.PopCount((uint)updated[i].Mask) ||
                nextButtons.Any(b => XInputInterop.ParseButtonName(b) == XInputButtons.None))
                throw new ArgumentException("全局快捷键须由两个或以上不同的按键组成，且不能包含 Guide");
        }

        for (int i = 0; i < updated.Length; i++)
        {
            var left = updated[i].Mask;
            if (!IsValidMask(left)) continue;
            for (int j = i + 1; j < updated.Length; j++)
            {
                var right = updated[j].Mask;
                if ((!changed[i] && !changed[j]) || !IsValidMask(right)) continue;
                var shared = left & right;
                if (shared == left || shared == right)
                    throw new ArgumentException("全局快捷键不能与其他动作重复，也不能完全包含另一组快捷键");
            }
        }
    }

    internal Decision Update(XInputButtons buttons, XInputButtons previous, Binding[] bindings, bool uiActive)
    {
        XInputButtons deferred = XInputButtons.None;
        GamepadCommand? command = null;
        int longest = 0;
        foreach (var binding in bindings)
        {
            if (!IsValidMask(binding.Mask) || (uiActive && (binding.Command is GamepadCommand.Insert or GamepadCommand.Mouse)))
                continue;
            deferred |= binding.Mask;
            int length = BitOperations.PopCount((uint)binding.Mask);
            if (!_claimed && (buttons & XInputButtons.Guide) == 0 && (buttons & binding.Mask) == binding.Mask && length > longest)
            {
                command = binding.Command;
                longest = length;
            }
        }

        if (command is not null || (buttons & XInputButtons.Guide) != 0)
        {
            _claimed = true;
            _pending = XInputButtons.None;
        }

        XInputButtons released = XInputButtons.None;
        if (!_claimed)
        {
            released = _pending & ~buttons;
            _pending = (_pending & buttons) | (buttons & ~previous & deferred);
        }

        if (buttons == XInputButtons.None) _claimed = false;
        return new(command, deferred, released);
    }

    internal void Reset()
    {
        _pending = XInputButtons.None;
        _claimed = false;
    }

    internal void ClearPendingNavigation() => _pending = XInputButtons.None;
}
