"""Run repeatable security checks against a disposable local PostgreSQL database."""

import argparse
from datetime import datetime, timezone
import os
from pathlib import Path
import secrets
import socket
import subprocess
import sys
import tempfile
import time
from urllib.error import URLError
from urllib.request import urlopen

from test_env import ROOT


SUITES = {
    "foundation": [],
    "authentication": ["--admin"],
    "authorization": ["--admin", "--records", "--grades", "--auditor", "--integrated", "--races"],
    "inputs": ["--admin", "--records", "--grades", "--auditor", "--integrated", "--inputs"],
    "all": ["--admin", "--records", "--grades", "--auditor", "--integrated", "--races", "--inputs"],
}
PROJECT = ROOT / "source" / "UniversityRecords"


def next_port():
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as listener:
        listener.bind(("127.0.0.1", 0))
        return listener.getsockname()[1]


def run(command, *, environment=None, capture=False):
    return subprocess.run(command, cwd=ROOT, env=environment, text=True, encoding="utf-8",
                          check=True, capture_output=capture, timeout=180)


def wait_for_app(process, port):
    for _ in range(40):
        if process.poll() is not None:
            raise RuntimeError("The fixture app exited before becoming healthy.")
        try:
            with urlopen(f"http://127.0.0.1:{port}/health", timeout=1) as response:
                if response.read() == b"Healthy":
                    return
        except (URLError, TimeoutError):
            time.sleep(0.25)
    raise RuntimeError("The fixture app failed its database health check.")


def verify(dotnet, suite):
    run([dotnet, "restore", str(PROJECT), "--locked-mode"])
    run([dotnet, "build", str(PROJECT), "--no-restore"])
    assembly = PROJECT / "bin" / "Debug" / "net10.0" / "UniversityRecords.dll"
    project = "assignment-is-check-" + secrets.token_hex(5)
    database_port, app_port = next_port(), next_port()
    while app_port == database_port:
        app_port = next_port()

    with tempfile.TemporaryDirectory(prefix="urs-verification-") as temp:
        env_file = Path(temp) / "fixture.env"
        values = {key: secrets.token_hex(24) for key in (
            "POSTGRES_PASSWORD", "URS_MIGRATION_PASSWORD", "URS_RUNTIME_PASSWORD", "URS_DEMO_PASSWORD")}
        values["URS_DB_PORT"] = str(database_port)
        env_file.write_text("".join(f"{k}={v}\n" for k, v in values.items()), encoding="utf-8")
        fixture_env = os.environ | values | {
            "URS_TEST_COMPOSE_PROJECT": project,
            "URS_TEST_ENV_FILE": str(env_file),
            "PYTHONIOENCODING": "utf-8",
            "PYTHONUNBUFFERED": "1",
        }
        compose = ["docker", "compose", "--project-directory", str(ROOT),
                   "--project-name", project, "--env-file", str(env_file)]
        try:
            run(compose + ["up", "-d", "--wait", "--wait-timeout", "60", "db"], environment=fixture_env)
            run([dotnet, str(assembly), "--initialize-db"], environment=fixture_env)
            app_env = {key: value for key, value in fixture_env.items()
                       if key not in {"POSTGRES_PASSWORD", "URS_MIGRATION_PASSWORD", "URS_DEMO_PASSWORD"}}
            app_env |= {"Logging__LogLevel__Default": "Warning", "Logging__LogLevel__Microsoft": "Warning"}
            with (Path(temp) / "server.log").open("wb") as server_log:
                with subprocess.Popen(
                    [dotnet, str(assembly), "--urls", f"http://127.0.0.1:{app_port}", "--contentRoot", str(PROJECT)],
                    cwd=ROOT, env=app_env, stdout=server_log, stderr=subprocess.STDOUT,
                    creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0,
                ) as process:
                    try:
                        wait_for_app(process, app_port)
                        command = [sys.executable, str(ROOT / "tests/security-smoke.py"), "--port", str(app_port)]
                        run(command + SUITES[suite], environment=fixture_env)
                        if suite in {"inputs", "all"}:
                            run([sys.executable, str(ROOT / "tests/browser-smoke.py"), "--port", str(app_port)],
                                environment=fixture_env)
                    finally:
                        if process.poll() is None:
                            process.terminate()
                            try:
                                process.wait(timeout=8)
                            except subprocess.TimeoutExpired:
                                process.kill()
                                process.wait(timeout=5)
        finally:
            run(compose + ["down", "--volumes", "--timeout", "3"], environment=fixture_env)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--suite", choices=SUITES, default="foundation")
    args = parser.parse_args()
    verify(args.dotnet, args.suite)
    print(f"{args.suite} verified on isolated PostgreSQL at {datetime.now(timezone.utc).isoformat()}")
