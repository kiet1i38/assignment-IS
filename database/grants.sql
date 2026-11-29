REVOKE ALL ON SCHEMA urs FROM PUBLIC;
REVOKE ALL ON ALL TABLES IN SCHEMA urs FROM PUBLIC;
GRANT USAGE ON SCHEMA urs TO urs_runtime;

GRANT SELECT ON urs.roles, urs.users, urs.user_roles, urs.sessions, urs.policy_guard,
    urs.student_profiles, urs.courses, urs.course_lecturers, urs.enrollments, urs.grades, urs.audit_logs
TO urs_runtime;

GRANT INSERT ON urs.users, urs.user_roles, urs.sessions, urs.student_profiles,
    urs.enrollments, urs.grades, urs.audit_logs TO urs_runtime;
GRANT UPDATE (enabled, password_hash) ON urs.users TO urs_runtime;
GRANT UPDATE (active_role) ON urs.sessions TO urs_runtime;
GRANT UPDATE (id) ON urs.policy_guard TO urs_runtime;
GRANT UPDATE (full_name, email, phone, address, version) ON urs.student_profiles TO urs_runtime;
GRANT UPDATE (status, version) ON urs.enrollments TO urs_runtime;
GRANT UPDATE (score, updated_by, version, updated_at) ON urs.grades TO urs_runtime;
GRANT DELETE ON urs.user_roles, urs.sessions TO urs_runtime;

ALTER DEFAULT PRIVILEGES IN SCHEMA urs REVOKE ALL ON TABLES FROM PUBLIC;
