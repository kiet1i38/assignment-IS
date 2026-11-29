\set ON_ERROR_STOP on

DO $$
DECLARE seeded integer;
BEGIN
    IF current_user <> 'urs_runtime' THEN
        RAISE EXCEPTION 'The test connection must use the runtime account';
    END IF;
    IF has_schema_privilege(current_user, 'urs', 'CREATE')
       OR has_database_privilege(current_user, current_database(), 'CREATE')
       OR has_table_privilege(current_user, 'urs.audit_logs', 'UPDATE')
       OR has_table_privilege(current_user, 'urs.audit_logs', 'DELETE')
       OR has_table_privilege(current_user, 'urs.audit_logs', 'TRUNCATE')
       OR has_table_privilege(current_user, 'urs.grades', 'DELETE')
       OR has_table_privilege(current_user, 'urs.__ef_migrations_history', 'SELECT') THEN
        RAISE EXCEPTION 'Runtime grants exceed the expected baseline';
    END IF;
    SELECT count(*) INTO seeded FROM urs.users
        WHERE username IN ('studenta','studentb','lecturera','lecturerb','registrar','auditor','admina','adminb','disabled','multi');
    IF seeded <> 10 THEN
        RAISE EXCEPTION 'Expected ten synthetic accounts';
    END IF;
    IF (SELECT count(DISTINCT password_hash) FROM urs.users) < seeded THEN
        RAISE EXCEPTION 'Expected independently salted synthetic hashes';
    END IF;
    IF EXISTS (SELECT 1 FROM urs.users WHERE password_hash NOT LIKE 'AQAAAA%') THEN
        RAISE EXCEPTION 'Expected ASP.NET Core Identity V3 hashes';
    END IF;
    IF NOT has_table_privilege(current_user, 'urs.audit_logs', 'INSERT')
       OR NOT has_table_privilege(current_user, 'urs.audit_logs', 'SELECT')
       OR NOT has_column_privilege(current_user, 'urs.users', 'enabled', 'UPDATE')
       OR NOT has_column_privilege(current_user, 'urs.sessions', 'active_role', 'UPDATE')
       OR NOT has_column_privilege(current_user, 'urs.enrollments', 'status', 'UPDATE') THEN
        RAISE EXCEPTION 'Missing required runtime grants';
    END IF;
END $$;

BEGIN;
SELECT id FROM urs.policy_guard WHERE id = 1 FOR UPDATE;
SELECT id FROM urs.users WHERE username = 'admina' FOR SHARE;
SELECT id FROM urs.enrollments WHERE id = '00000000-0000-4000-8000-000000000301' FOR UPDATE;
ROLLBACK;
SELECT 'Runtime grants, locks and ten independently salted synthetic hashes verified.';
