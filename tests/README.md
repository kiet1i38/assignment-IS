# University Records verification

`test-cases.csv` defines the fixed 20 assignment tests and 28 original cases. The schedule in [design/test-milestones.csv](../design/test-milestones.csv) identifies their prerequisites.

Install the project SDK, Docker Compose and Python. Start Docker Desktop and run from the repository root.

```text
python tests/run.py --suite foundation
python tests/run.py --suite authentication
python tests/run.py --suite authorization
python tests/run.py --suite inputs
python tests/run.py --suite all
```

Each run builds the locked project and creates a new localhost-only PostgreSQL database with generated secrets. The runner applies migrations, seeds accounts and starts the app as the limited runtime database user. It cleans up the application process, container, volume and temporary credentials for that run.

To use the browser checks, first install the Python dependencies and the matching Chromium build.

```text
python -m pip install -r tests/requirements.txt
python -m playwright install chromium
```

Individual smoke scripts use the default local demo at port 5186 and read the synthetic password from the ignored `.env`. The isolated runner uses its own fixture configuration. Execute fixtures only against the loopback application created by this repository.
