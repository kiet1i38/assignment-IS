from pathlib import Path
import os
import subprocess


ROOT = Path(__file__).resolve().parents[1]


def fixture_setting(key):
    config = Path(os.environ.get("URS_TEST_ENV_FILE", ROOT / ".env"))
    for line in config.read_text(encoding="utf-8-sig").splitlines():
        name, _, value = line.partition("=")
        if name == key and value:
            return value
    raise RuntimeError(f"Missing synthetic fixture setting {key}.")


def compose_command():
    command = ["docker", "compose", "--project-directory", str(ROOT)]
    if project := os.environ.get("URS_TEST_COMPOSE_PROJECT"):
        command += ["--project-name", project, "--env-file", os.environ["URS_TEST_ENV_FILE"]]
    return command


def require_isolated_fixture():
    if not os.environ.get("URS_TEST_COMPOSE_PROJECT", "").startswith("assignment-is-check-"):
        raise RuntimeError("This test requires a disposable database created by tests/run.py.")


def db_query(sql, *, migrator=False):
    if migrator:
        require_isolated_fixture()
    connection = (
        'PGPASSWORD="$URS_MIGRATION_PASSWORD" exec psql --no-psqlrc -h 127.0.0.1 -U urs_migrator'
        if migrator else
        'PGPASSWORD="$URS_RUNTIME_PASSWORD" exec psql --no-psqlrc -h 127.0.0.1 -U urs_runtime'
    )
    result = subprocess.run(
        compose_command() + ["exec", "-T", "db", "sh", "-c",
                             connection + " -d university_records -v ON_ERROR_STOP=1 -qAt"],
        input=sql, text=True, capture_output=True, cwd=ROOT, timeout=20,
    )
    if result.returncode != 0:
        raise RuntimeError("PostgreSQL verification command failed: " + result.stderr.strip())
    return result.stdout.rstrip("\r\n")
