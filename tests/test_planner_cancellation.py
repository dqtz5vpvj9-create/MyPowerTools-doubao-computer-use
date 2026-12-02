import asyncio
from pathlib import Path
import sys
from types import SimpleNamespace
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "original-source/computer_use/planner/src/planner"))
from client.model_client import ChatModelClient


class ModelCancellationTests(unittest.IsolatedAsyncioTestCase):
    async def test_cancelling_run_interrupts_pending_model_io(self):
        entered = asyncio.Event()
        released = asyncio.Event()

        async def pending(**kwargs):
            entered.set()
            try:
                await asyncio.Future()
            finally:
                released.set()

        sdk = SimpleNamespace(chat=SimpleNamespace(completions=SimpleNamespace(create=pending)))
        with patch("client.model_client.get_models", return_value={"fixture": SimpleNamespace(max_images=1)}):
            client = ChatModelClient(sdk, "fixture")
        task = asyncio.create_task(client.process_screenshot_and_update_history_messages("fixture"))
        await asyncio.wait_for(entered.wait(), timeout=1)
        task.cancel()
        with self.assertRaises(asyncio.CancelledError):
            await asyncio.wait_for(task, timeout=1)
        self.assertTrue(released.is_set())


if __name__ == "__main__":
    unittest.main()
