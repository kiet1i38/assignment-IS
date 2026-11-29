using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniversityRecords.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "urs");

            migrationBuilder.CreateTable(
                name: "courses",
                schema: "urs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    course_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_courses", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "policy_guard",
                schema: "urs",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_policy_guard", x => x.id);
                    table.CheckConstraint("singleton_guard", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "roles",
                schema: "urs",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roles", x => x.code);
                    table.CheckConstraint("role_code", "code IN ('STUDENT','LECTURER','REGISTRAR','SECURITY_AUDITOR','SYSTEM_ADMINISTRATOR')");
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "urs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    username = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                    table.CheckConstraint("normalized_username", "username = lower(btrim(username)) AND length(username) >= 3");
                    table.CheckConstraint("password_hash_length", "length(password_hash) BETWEEN 20 AND 512");
                });

            migrationBuilder.CreateTable(
                name: "audit_logs",
                schema: "urs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    active_role = table.Column<string>(type: "character varying(32)", nullable: true),
                    event_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    target_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    detail_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurrence = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_logs", x => x.id);
                    table.CheckConstraint("audit_event_result", "result IN ('SUCCESS','DENIED') AND ((result = 'DENIED') = (event_type IN ('LOGIN_FAILURE','GRADE_WRITE_REJECTED','RECORD_ACCESS_REJECTED')))");
                    table.CheckConstraint("audit_event_type", "event_type IN ('LOGIN_SUCCESS','LOGIN_FAILURE','LOGOUT','USER_CREATED','USER_DISABLED','ROLE_ASSIGNED','ROLE_REMOVED','GRADE_CREATED','GRADE_UPDATED','GRADE_WRITE_REJECTED','RECORD_ACCESS_REJECTED')");
                    table.CheckConstraint("audit_occurrence", "CASE WHEN event_type = 'ROLE_ASSIGNED' THEN occurrence IN ('STUDENT','LECTURER','REGISTRAR','SECURITY_AUDITOR','SYSTEM_ADMINISTRATOR') ELSE occurrence = 'ONCE' END");
                    table.ForeignKey(
                        name: "FK_audit_logs_roles_active_role",
                        column: x => x.active_role,
                        principalSchema: "urs",
                        principalTable: "roles",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_audit_logs_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalSchema: "urs",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "course_lecturers",
                schema: "urs",
                columns: table => new
                {
                    course_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lecturer_user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_course_lecturers", x => new { x.course_id, x.lecturer_user_id });
                    table.ForeignKey(
                        name: "FK_course_lecturers_courses_course_id",
                        column: x => x.course_id,
                        principalSchema: "urs",
                        principalTable: "courses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_course_lecturers_users_lecturer_user_id",
                        column: x => x.lecturer_user_id,
                        principalSchema: "urs",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sessions",
                schema: "urs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    active_role = table.Column<string>(type: "character varying(32)", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sessions", x => x.id);
                    table.ForeignKey(
                        name: "FK_sessions_roles_active_role",
                        column: x => x.active_role,
                        principalSchema: "urs",
                        principalTable: "roles",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sessions_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "urs",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "student_profiles",
                schema: "urs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    full_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    address = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_student_profiles", x => x.id);
                    table.CheckConstraint("student_required_fields", "length(btrim(student_code)) > 0 AND length(btrim(full_name)) > 0");
                    table.CheckConstraint("student_version", "version >= 0");
                    table.ForeignKey(
                        name: "FK_student_profiles_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "urs",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_roles",
                schema: "urs",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_code = table.Column<string>(type: "character varying(32)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_roles", x => new { x.user_id, x.role_code });
                    table.ForeignKey(
                        name: "FK_user_roles_roles_role_code",
                        column: x => x.role_code,
                        principalSchema: "urs",
                        principalTable: "roles",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_roles_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "urs",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "enrollments",
                schema: "urs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    course_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_enrollments", x => x.id);
                    table.CheckConstraint("enrollment_status", "status IN ('ACTIVE','WITHDRAWN')");
                    table.CheckConstraint("enrollment_version", "version >= 0");
                    table.ForeignKey(
                        name: "FK_enrollments_courses_course_id",
                        column: x => x.course_id,
                        principalSchema: "urs",
                        principalTable: "courses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_enrollments_student_profiles_student_id",
                        column: x => x.student_id,
                        principalSchema: "urs",
                        principalTable: "student_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "grades",
                schema: "urs",
                columns: table => new
                {
                    enrollment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    score = table.Column<decimal>(type: "numeric", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grades", x => x.enrollment_id);
                    table.CheckConstraint("grade_score", "score BETWEEN 0 AND 10 AND scale(score) <= 2");
                    table.CheckConstraint("grade_version", "version >= 0");
                    table.ForeignKey(
                        name: "FK_grades_enrollments_enrollment_id",
                        column: x => x.enrollment_id,
                        principalSchema: "urs",
                        principalTable: "enrollments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_grades_users_updated_by",
                        column: x => x.updated_by,
                        principalSchema: "urs",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_active_role",
                schema: "urs",
                table: "audit_logs",
                column: "active_role");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_actor_user_id",
                schema: "urs",
                table: "audit_logs",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_occurred_at_id",
                schema: "urs",
                table: "audit_logs",
                columns: new[] { "occurred_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_request_id_event_type_occurrence",
                schema: "urs",
                table: "audit_logs",
                columns: new[] { "request_id", "event_type", "occurrence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_course_lecturers_lecturer_user_id",
                schema: "urs",
                table: "course_lecturers",
                column: "lecturer_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_courses_course_code",
                schema: "urs",
                table: "courses",
                column: "course_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_enrollments_course_id",
                schema: "urs",
                table: "enrollments",
                column: "course_id");

            migrationBuilder.CreateIndex(
                name: "IX_enrollments_student_id_course_id",
                schema: "urs",
                table: "enrollments",
                columns: new[] { "student_id", "course_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_grades_updated_by",
                schema: "urs",
                table: "grades",
                column: "updated_by");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_active_role",
                schema: "urs",
                table: "sessions",
                column: "active_role");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_expires_at",
                schema: "urs",
                table: "sessions",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_user_id",
                schema: "urs",
                table: "sessions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_student_profiles_student_code",
                schema: "urs",
                table: "student_profiles",
                column: "student_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_student_profiles_user_id",
                schema: "urs",
                table: "student_profiles",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_role_code",
                schema: "urs",
                table: "user_roles",
                column: "role_code");

            migrationBuilder.CreateIndex(
                name: "IX_users_username",
                schema: "urs",
                table: "users",
                column: "username",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_logs",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "course_lecturers",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "grades",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "policy_guard",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "sessions",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "user_roles",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "enrollments",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "roles",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "courses",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "student_profiles",
                schema: "urs");

            migrationBuilder.DropTable(
                name: "users",
                schema: "urs");
        }
    }
}
