\getenv migration_password URS_MIGRATION_PASSWORD
\getenv runtime_password URS_RUNTIME_PASSWORD

CREATE ROLE urs_migrator LOGIN PASSWORD :'migration_password' NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE ROLE urs_runtime LOGIN PASSWORD :'runtime_password' NOSUPERUSER NOCREATEDB NOCREATEROLE;
ALTER DATABASE university_records OWNER TO urs_migrator;
REVOKE ALL ON DATABASE university_records FROM PUBLIC;
GRANT CONNECT ON DATABASE university_records TO urs_migrator, urs_runtime;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
CREATE SCHEMA urs AUTHORIZATION urs_migrator;
REVOKE ALL ON SCHEMA urs FROM PUBLIC;
ALTER ROLE urs_migrator IN DATABASE university_records SET search_path TO urs, pg_catalog;
ALTER ROLE urs_runtime IN DATABASE university_records SET search_path TO urs, pg_catalog;
