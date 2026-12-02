"""Exercise the built controller with private runtime state and a unique pipe."""
import ctypes
import json
import os
from pathlib import Path
import struct
import subprocess
import tempfile
import time
import unittest
import uuid


@unittest.skipUnless(os.name == "nt", "Windows controller")
class ControllerPipeTests(unittest.TestCase):
    def test_incomplete_frame_releases_listener_for_next_command(self):
        service = Path(__file__).resolve().parents[1] / "current-integration/src/DoubaoAgent.Controller.Service"
        dll = service / "bin/Debug/net8.0/DoubaoAgent.Controller.Service.dll"
        name = "doubao-regression-" + uuid.uuid4().hex
        pipe = r"\\.\pipe" + "\\" + name

        def connect():
            deadline = time.monotonic() + 10
            while time.monotonic() < deadline:
                if ctypes.windll.kernel32.WaitNamedPipeW(pipe, 200):
                    return open(pipe, "r+b", buffering=0)
                time.sleep(0.05)
            self.fail("controller did not accept a client")

        with tempfile.TemporaryDirectory() as root:
            process = subprocess.Popen(
                ["dotnet", str(dll), "--pipe", name, "--runtime-root", root],
                env={**os.environ, "DOUBAO_COMPUTER_USE_DATA_ROOT": root},
                creationflags=subprocess.CREATE_NO_WINDOW,
            )
            try:
                with connect() as stalled:
                    stalled.write(b"\x04")
                    with connect() as healthy:
                        command = b'{"command":"ping"}'
                        healthy.write(struct.pack("<I", len(command)) + command)
                        size, = struct.unpack("<I", healthy.read(4))
                        self.assertTrue(json.loads(healthy.read(size))["data"]["pong"])
            finally:
                process.terminate()
                process.wait(timeout=5)


if __name__ == "__main__":
    unittest.main()
