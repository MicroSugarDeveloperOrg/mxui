"""No UI, GPU or device required. Run with python -B test_readback.py."""
from pathlib import Path
import subprocess
import unittest
from unittest.mock import call, patch
from PIL import Image, ImageDraw
import readback


class ProbeTests(unittest.TestCase):
    @patch("readback.png")
    @patch("readback.run")
    def test_linux_capture_waits_for_viewable_window(self, run, png):
        tree = b'  0x123 "Mxui C143": (...)\n'
        owner = b"_NET_WM_PID(CARDINAL) = 42\n"
        for state in (b"IsUnMapped", b"IsUnviewable"):
            with self.subTest(state=state):
                run.reset_mock()
                run.side_effect = [tree, owner, b"  Map State: " + state + b"\n"]
                self.assertIsNone(readback.linux_capture(42))
                self.assertEqual(run.call_args_list, [
                    call("xwininfo", "-root", "-tree"),
                    call("xprop", "-id", "0x123", "_NET_WM_PID"),
                    call("xwininfo", "-id", "0x123"),
                ])
                png.assert_not_called()

        run.side_effect = [tree, owner, b"  Map State: IsViewable\n", b"frame"]
        self.assertIs(readback.linux_capture(42), png.return_value)
        run.assert_called_with("import", "-window", "0x123", "png:-")
        png.assert_called_once_with(b"frame")

    def test_ios_reads_named_file_and_cleans_up(self):
        paths = []

        def sim(*args):
            self.assertEqual(args[:-1], ("io", "booted", "screenshot", "--type=png"))
            target = Path(args[-1])
            self.assertTrue(target.is_absolute())
            paths.append(target)
            Image.new("RGB", (8, 6), "red").save(target)
            return b""

        image = readback.ios_capture(sim)
        self.assertEqual(image.getpixel((0, 0)), (255, 0, 0))
        self.assertFalse(paths[0].parent.exists())

    def test_mac_capture_by_process_and_title_even_when_floating(self):
        from types import SimpleNamespace
        windows = [
            dict(kCGWindowOwnerPID=8, kCGWindowName="Mxui C143", kCGWindowNumber=1),
            dict(kCGWindowOwnerPID=9, kCGWindowName="Other", kCGWindowNumber=2),
            dict(kCGWindowOwnerPID=9, kCGWindowName="Mxui C143", kCGWindowNumber=3, kCGWindowLayer=3),
        ]
        quartz = SimpleNamespace(kCGWindowListOptionOnScreenOnly=1, CGWindowListCopyWindowInfo=lambda *_: windows)

        def capture(*args):
            self.assertEqual(args[-2], "3")
            Image.new("RGB", (8, 6), "red").save(args[-1])

        with patch.dict("sys.modules", Quartz=quartz), patch("readback.run", capture):
            self.assertIsNone(readback.mac_capture(7))
            self.assertEqual(readback.mac_capture(9).size, (8, 6))

    def test_frame(self):
        for color in ("black", "white", "red"):
            self.assertFalse(readback.matches(Image.new("RGB", (256, 256), color)))
        image = Image.new("RGB", (256, 256))
        ImageDraw.Draw(image).rectangle((80, 80, 175, 175), fill="red")
        self.assertTrue(readback.matches(image))

    @patch("readback.png")
    def test_fold_frame(self, png):
        from unittest.mock import Mock
        adb = Mock(side_effect=[
            b"  Display: mDisplayId=0 (organized)\n  mCurrentFocus=Window{aa u0 org.probe/.Activity}",
            b"  Display 3:\n    mDisplayId=3\n    mPrimaryDisplayDevice=Other(local:900)\n"
            b"  Display 0:\n    mDisplayId=0\n    mPrimaryDisplayDevice=Inner(local:123456789123456789)\n",
            b"image"])
        self.assertIs(readback.android_frame(adb, "org.probe"), png.return_value)
        adb.assert_called_with("exec-out", "screencap", "-d", "123456789123456789", "-p")
        png.assert_called_once_with(b"image")

    def test_android_frame_rejects_other_packages_and_displays(self):
        from unittest.mock import Mock
        adb = Mock(return_value=b"Display: mDisplayId=0\nmCurrentFocus=Window{aa u0 org.probe.other/.Activity}\n"
                                b"Display: mDisplayId=3\nmCurrentFocus=Window{bb u0 org.probe/.Activity}")
        self.assertIsNone(readback.android_frame(adb, "org.probe"))
        adb.assert_called_once_with("shell", "dumpsys", "window", "displays")


if __name__ == "__main__":
    unittest.main()
