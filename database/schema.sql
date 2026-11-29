DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'urs') THEN
        CREATE SCHEMA urs;
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS urs.__ef_migrations_history (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___ef_migrations_history" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;
DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'urs') THEN
        CREATE SCHEMA urs;
    END IF;
END $EF$;

CREATE TABLE urs.courses (
    id uuid NOT NULL,
    course_code character varying(32) NOT NULL,
    title character varying(120) NOT NULL,
    CONSTRAINT "PK_courses" PRIMARY KEY (id)
);

CREATE TABLE urs.policy_guard (
    id smallint NOT NULL,
    CONSTRAINT "PK_policy_guard" PRIMARY KEY (id),
    CONSTRAINT singleton_guard CHECK (id = 1)
);

CREATE TABLE urs.roles (
    code character varying(32) NOT NULL,
    CONSTRAINT "PK_roles" PRIMARY KEY (code),
    CONSTRAINT role_code CHECK (code IN ('STUDENT','LECTURER','REGISTRAR','SECURITY_AUDITOR','SYSTEM_ADMINISTRATOR'))
);

CREATE TABLE urs.users (
    id uuid NOT NULL,
    username character varying(64) NOT NULL,
    password_hash text NOT NULL,
    enabled boolean NOT NULL,
    created_at timestamp with time zone NOT NULL,
    CONSTRAINT "PK_users" PRIMARY KEY (id),
    CONSTRAINT normalized_username CHECK (username = lower(btrim(username)) AND length(username) >= 3),
    CONSTRAINT password_hash_length CHECK (length(password_hash) BETWEEN 20 AND 512)
);

CREATE TABLE urs.audit_logs (
    id uuid NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    actor_user_id uuid,
    active_role character varying(32),
    event_type character varying(40) NOT NULL,
    target_type character varying(32) NOT NULL,
    target_id uuid,
    result character varying(8) NOT NULL,
    detail_code character varying(64) NOT NULL,
    request_id uuid NOT NULL,
    occurrence character varying(32) NOT NULL,
    CONSTRAINT "PK_audit_logs" PRIMARY KEY (id),
    CONSTRAINT audit_event_result CHECK (result IN ('SUCCESS','DENIED') AND ((result = 'DENIED') = (event_type IN ('LOGIN_FAILURE','GRADE_WRITE_REJECTED','RECORD_ACCESS_REJECTED')))),
    CONSTRAINT audit_event_type CHECK (event_type IN ('LOGIN_SUCCESS','LOGIN_FAILURE','LOGOUT','USER_CREATED','USER_DISABLED','ROLE_ASSIGNED','ROLE_REMOVED','GRADE_CREATED','GRADE_UPDATED','GRADE_WRITE_REJECTED','RECORD_ACCESS_REJECTED')),
    CONSTRAINT audit_occurrence CHECK (CASE WHEN event_type = 'ROLE_ASSIGNED' THEN occurrence IN ('STUDENT','LECTURER','REGISTRAR','SECURITY_AUDITOR','SYSTEM_ADMINISTRATOR') ELSE occurrence = 'ONCE' END),
    CONSTRAINT "FK_audit_logs_roles_active_role" FOREIGN KEY (active_role) REFERENCES urs.roles (code) ON DELETE RESTRICT,
    CONSTRAINT "FK_audit_logs_users_actor_user_id" FOREIGN KEY (actor_user_id) REFERENCES urs.users (id) ON DELETE RESTRICT
);

CREATE TABLE urs.course_lecturers (
    course_id uuid NOT NULL,
    lecturer_user_id uuid NOT NULL,
    CONSTRAINT "PK_course_lecturers" PRIMARY KEY (course_id, lecturer_user_id),
    CONSTRAINT "FK_course_lecturers_courses_course_id" FOREIGN KEY (course_id) REFERENCES urs.courses (id) ON DELETE RESTRICT,
    CONSTRAINT "FK_course_lecturers_users_lecturer_user_id" FOREIGN KEY (lecturer_user_id) REFERENCES urs.users (id) ON DELETE RESTRICT
);

CREATE TABLE urs.sessions (
    id uuid NOT NULL,
    user_id uuid NOT NULL,
    active_role character varying(32),
    expires_at timestamp with time zone NOT NULL,
    CONSTRAINT "PK_sessions" PRIMARY KEY (id),
    CONSTRAINT "FK_sessions_roles_active_role" FOREIGN KEY (active_role) REFERENCES urs.roles (code) ON DELETE RESTRICT,
    CONSTRAINT "FK_sessions_users_user_id" FOREIGN KEY (user_id) REFERENCES urs.users (id) ON DELETE RESTRICT
);

CREATE TABLE urs.student_profiles (
    id uuid NOT NULL,
    user_id uuid NOT NULL,
    student_code character varying(32) NOT NULL,
    full_name character varying(120) NOT NULL,
    email character varying(254) NOT NULL,
    phone character varying(32) NOT NULL,
    address character varying(255) NOT NULL,
    version bigint NOT NULL,
    CONSTRAINT "PK_student_profiles" PRIMARY KEY (id),
    CONSTRAINT student_required_fields CHECK (length(btrim(student_code)) > 0 AND length(btrim(full_name)) > 0),
    CONSTRAINT student_version CHECK (version >= 0),
    CONSTRAINT "FK_student_profiles_users_user_id" FOREIGN KEY (user_id) REFERENCES urs.users (id) ON DELETE RESTRICT
);

CREATE TABLE urs.user_roles (
    user_id uuid NOT NULL,
    role_code character varying(32) NOT NULL,
    CONSTRAINT "PK_user_roles" PRIMARY KEY (user_id, role_code),
    CONSTRAINT "FK_user_roles_roles_role_code" FOREIGN KEY (role_code) REFERENCES urs.roles (code) ON DELETE RESTRICT,
    CONSTRAINT "FK_user_roles_users_user_id" FOREIGN KEY (user_id) REFERENCES urs.users (id) ON DELETE RESTRICT
);

CREATE TABLE urs.enrollments (
    id uuid NOT NULL,
    student_id uuid NOT NULL,
    course_id uuid NOT NULL,
    status character varying(12) NOT NULL,
    version bigint NOT NULL,
    CONSTRAINT "PK_enrollments" PRIMARY KEY (id),
    CONSTRAINT enrollment_status CHECK (status IN ('ACTIVE','WITHDRAWN')),
    CONSTRAINT enrollment_version CHECK (version >= 0),
    CONSTRAINT "FK_enrollments_courses_course_id" FOREIGN KEY (course_id) REFERENCES urs.courses (id) ON DELETE RESTRICT,
    CONSTRAINT "FK_enrollments_student_profiles_student_id" FOREIGN KEY (student_id) REFERENCES urs.student_profiles (id) ON DELETE RESTRICT
);

CREATE TABLE urs.grades (
    enrollment_id uuid NOT NULL,
    score numeric NOT NULL,
    updated_by uuid NOT NULL,
    version bigint NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    CONSTRAINT "PK_grades" PRIMARY KEY (enrollment_id),
    CONSTRAINT grade_score CHECK (score BETWEEN 0 AND 10 AND scale(score) <= 2),
    CONSTRAINT grade_version CHECK (version >= 0),
    CONSTRAINT "FK_grades_enrollments_enrollment_id" FOREIGN KEY (enrollment_id) REFERENCES urs.enrollments (id) ON DELETE RESTRICT,
    CONSTRAINT "FK_grades_users_updated_by" FOREIGN KEY (updated_by) REFERENCES urs.users (id) ON DELETE RESTRICT
);

CREATE INDEX "IX_audit_logs_active_role" ON urs.audit_logs (active_role);

CREATE INDEX "IX_audit_logs_actor_user_id" ON urs.audit_logs (actor_user_id);

CREATE INDEX "IX_audit_logs_occurred_at_id" ON urs.audit_logs (occurred_at, id);

CREATE UNIQUE INDEX "IX_audit_logs_request_id_event_type_occurrence" ON urs.audit_logs (request_id, event_type, occurrence);

CREATE INDEX "IX_course_lecturers_lecturer_user_id" ON urs.course_lecturers (lecturer_user_id);

CREATE UNIQUE INDEX "IX_courses_course_code" ON urs.courses (course_code);

CREATE INDEX "IX_enrollments_course_id" ON urs.enrollments (course_id);

CREATE UNIQUE INDEX "IX_enrollments_student_id_course_id" ON urs.enrollments (student_id, course_id);

CREATE INDEX "IX_grades_updated_by" ON urs.grades (updated_by);

CREATE INDEX "IX_sessions_active_role" ON urs.sessions (active_role);

CREATE INDEX "IX_sessions_expires_at" ON urs.sessions (expires_at);

CREATE INDEX "IX_sessions_user_id" ON urs.sessions (user_id);

CREATE UNIQUE INDEX "IX_student_profiles_student_code" ON urs.student_profiles (student_code);

CREATE UNIQUE INDEX "IX_student_profiles_user_id" ON urs.student_profiles (user_id);

CREATE INDEX "IX_user_roles_role_code" ON urs.user_roles (role_code);

CREATE UNIQUE INDEX "IX_users_username" ON urs.users (username);

INSERT INTO urs.__ef_migrations_history ("MigrationId", "ProductVersion")
VALUES ('20261129060933_InitialRecords', '10.0.15');

COMMIT;
