/*
    ODM-NX Core / ParamEngine independent schema (v1)
    Target: SQL Server 2019+
    Notes:
      - This schema belongs to the module; do not join it to NX-lims tables by foreign key.
      - External identifiers (test item, standard id, buyer code, scope id) are opaque strings.
      - condition_tree_json / payload_json are versioned JSON documents.
*/

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'param_engine')
    EXEC(N'CREATE SCHEMA param_engine');
GO

/* ============================================================
   1. Published immutable rule-set snapshots (runtime read path)
   ============================================================ */
IF OBJECT_ID(N'param_engine.rule_set_versions', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.rule_set_versions
    (
        id               UNIQUEIDENTIFIER NOT NULL
            CONSTRAINT pk_rule_set_versions PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        version          NVARCHAR(64)     NOT NULL,
        schema_version   NVARCHAR(32)     NOT NULL CONSTRAINT df_rsv_schema_version DEFAULT N'1.0',
        payload_json     NVARCHAR(MAX)    NOT NULL,
        is_active        BIT              NOT NULL CONSTRAINT df_rsv_is_active DEFAULT (0),
        published_at_utc DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_rsv_published DEFAULT SYSUTCDATETIME(),
        CONSTRAINT ux_rule_set_versions_version UNIQUE (version),
        CONSTRAINT ck_rsv_payload_json CHECK (ISJSON(payload_json) = 1)
    );

    CREATE INDEX ix_rule_set_versions_active
        ON param_engine.rule_set_versions (is_active, published_at_utc DESC);
END;
GO

/* ============================================================
   2. Editable definitions (admin/import path)
   ============================================================ */

IF OBJECT_ID(N'param_engine.param_structures', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.param_structures
    (
        id                      NVARCHAR(64)  NOT NULL
            CONSTRAINT pk_param_structures PRIMARY KEY,
        param_name              NVARCHAR(128) NOT NULL,
        schema_json             NVARCHAR(MAX) NULL,
        allowed_value_json      NVARCHAR(MAX) NULL,
        status                  INT           NOT NULL CONSTRAINT df_ps_status DEFAULT (1),
        effective_date          DATETIMEOFFSET(7) NULL,
        engine_layer            INT           NULL,
        is_eligible_as_condition BIT          NOT NULL CONSTRAINT df_ps_eligible DEFAULT (0),
        formula_id              NVARCHAR(64)  NULL,
        created_at_utc          DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_ps_created DEFAULT SYSUTCDATETIME(),
        updated_at_utc          DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_ps_updated DEFAULT SYSUTCDATETIME(),
        CONSTRAINT ck_ps_schema_json CHECK (schema_json IS NULL OR ISJSON(schema_json) = 1),
        CONSTRAINT ck_ps_allowed_value_json CHECK (allowed_value_json IS NULL OR ISJSON(allowed_value_json) = 1)
    );
END;
GO

IF OBJECT_ID(N'param_engine.formulas', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.formulas
    (
        id                   NVARCHAR(64)  NOT NULL
            CONSTRAINT pk_formulas PRIMARY KEY,
        name                 NVARCHAR(128) NOT NULL,
        param_name           NVARCHAR(128) NOT NULL,
        condition_fields_json NVARCHAR(MAX) NULL,
        expression_template  NVARCHAR(MAX) NULL,
        description          NVARCHAR(MAX) NULL,
        version              INT           NOT NULL CONSTRAINT df_formulas_version DEFAULT (1),
        effective_date       DATETIMEOFFSET(7) NULL,
        is_active            BIT           NOT NULL CONSTRAINT df_formulas_active DEFAULT (1),
        engine_layer         INT           NULL,
        created_at_utc       DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_formulas_created DEFAULT SYSUTCDATETIME(),
        updated_at_utc       DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_formulas_updated DEFAULT SYSUTCDATETIME(),
        CONSTRAINT ck_formulas_condition_fields_json
            CHECK (condition_fields_json IS NULL OR ISJSON(condition_fields_json) = 1)
    );
END;
GO

IF OBJECT_ID(N'param_engine.standard_families', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.standard_families
    (
        id                NVARCHAR(64)  NOT NULL
            CONSTRAINT pk_standard_families PRIMARY KEY,
        standard_family_code NVARCHAR(128) NOT NULL,
        version           INT           NOT NULL CONSTRAINT df_sf_version DEFAULT (1),
        effective_date    DATETIMEOFFSET(7) NULL,
        created_at_utc    DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_sf_created DEFAULT SYSUTCDATETIME(),
        updated_at_utc    DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_sf_updated DEFAULT SYSUTCDATETIME(),
        CONSTRAINT ux_sf_code_version UNIQUE (standard_family_code, version)
    );
END;
GO

IF OBJECT_ID(N'param_engine.param_rules', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.param_rules
    (
        id                      NVARCHAR(64)   NOT NULL
            CONSTRAINT pk_param_rules PRIMARY KEY,
        formula_id              NVARCHAR(64)   NULL,
        structure_id            NVARCHAR(64)   NULL,
        param_name              NVARCHAR(128)  NOT NULL,
        priority                INT            NOT NULL CONSTRAINT df_pr_priority DEFAULT (100),
        condition_tree_json     NVARCHAR(MAX)  NOT NULL,
        condition_schema_version NVARCHAR(32)  NOT NULL CONSTRAINT df_pr_condition_schema DEFAULT N'1.0',
        actions_json            NVARCHAR(MAX)  NOT NULL CONSTRAINT df_pr_actions DEFAULT N'[]',
        stop_on_match           BIT            NOT NULL CONSTRAINT df_pr_stop DEFAULT (0),
        is_active               BIT            NOT NULL CONSTRAINT df_pr_active DEFAULT (0),
        engine_layer            INT            NULL,
        created_at_utc          DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_pr_created DEFAULT SYSUTCDATETIME(),
        updated_at_utc          DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_pr_updated DEFAULT SYSUTCDATETIME(),
        CONSTRAINT fk_pr_formula FOREIGN KEY (formula_id)
            REFERENCES param_engine.formulas (id),
        CONSTRAINT fk_pr_structure FOREIGN KEY (structure_id)
            REFERENCES param_engine.param_structures (id),
        CONSTRAINT ck_pr_condition_tree_json CHECK (ISJSON(condition_tree_json) = 1),
        CONSTRAINT ck_pr_actions_json CHECK (ISJSON(actions_json) = 1),
        CONSTRAINT ck_pr_priority CHECK (priority >= 1)
    );

    CREATE INDEX ix_param_rules_active_priority
        ON param_engine.param_rules (is_active, priority, id);
    CREATE INDEX ix_param_rules_structure
        ON param_engine.param_rules (structure_id, is_active);
    CREATE INDEX ix_param_rules_formula
        ON param_engine.param_rules (formula_id, is_active);
END;
GO

IF OBJECT_ID(N'param_engine.formula_standard_families', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.formula_standard_families
    (
        formula_id         NVARCHAR(64) NOT NULL,
        standard_family_id NVARCHAR(64) NOT NULL,
        CONSTRAINT pk_formula_standard_families PRIMARY KEY (formula_id, standard_family_id),
        CONSTRAINT fk_fsf_formula FOREIGN KEY (formula_id)
            REFERENCES param_engine.formulas (id) ON DELETE CASCADE,
        CONSTRAINT fk_fsf_standard_family FOREIGN KEY (standard_family_id)
            REFERENCES param_engine.standard_families (id) ON DELETE CASCADE
    );
END;
GO

IF OBJECT_ID(N'param_engine.structure_standard_families', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.structure_standard_families
    (
        structure_id       NVARCHAR(64) NOT NULL,
        standard_family_id NVARCHAR(64) NOT NULL,
        CONSTRAINT pk_structure_standard_families PRIMARY KEY (structure_id, standard_family_id),
        CONSTRAINT fk_ssf_structure FOREIGN KEY (structure_id)
            REFERENCES param_engine.param_structures (id) ON DELETE CASCADE,
        CONSTRAINT fk_ssf_standard_family FOREIGN KEY (standard_family_id)
            REFERENCES param_engine.standard_families (id) ON DELETE CASCADE
    );
END;
GO

/* ============================================================
   3. Optional condition pool persistence.
      Host may keep this table itself; scope_id/scope_type are
      deliberately not foreign keys to checklist/order tables.
   ============================================================ */
IF OBJECT_ID(N'param_engine.condition_pools', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.condition_pools
    (
        id              UNIQUEIDENTIFIER NOT NULL
            CONSTRAINT pk_condition_pools PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        scope_type      NVARCHAR(32)  NOT NULL,
        scope_id        NVARCHAR(64)  NOT NULL,
        conditions_json NVARCHAR(MAX) NOT NULL,
        status          INT           NOT NULL CONSTRAINT df_cp_status DEFAULT (1),
        created_at_utc  DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_cp_created DEFAULT SYSUTCDATETIME(),
        CONSTRAINT ck_cp_conditions_json CHECK (ISJSON(conditions_json) = 1)
    );

    CREATE INDEX ix_condition_pools_scope
        ON param_engine.condition_pools (scope_type, scope_id, created_at_utc DESC);
END;
GO

/* ============================================================
   4. Audit trail (optional for ODM release management)
   ============================================================ */
IF OBJECT_ID(N'param_engine.rule_set_audit_logs', N'U') IS NULL
BEGIN
    CREATE TABLE param_engine.rule_set_audit_logs
    (
        id          UNIQUEIDENTIFIER NOT NULL
            CONSTRAINT pk_rule_set_audit_logs PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        version     NVARCHAR(64)  NOT NULL,
        action      NVARCHAR(32)  NOT NULL,
        actor       NVARCHAR(128) NULL,
        detail_json NVARCHAR(MAX) NULL,
        occurred_at_utc DATETIMEOFFSET(7) NOT NULL CONSTRAINT df_rsal_occurred DEFAULT SYSUTCDATETIME(),
        CONSTRAINT ck_rsal_detail_json CHECK (detail_json IS NULL OR ISJSON(detail_json) = 1)
    );
END;
GO
