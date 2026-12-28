-- ODM-NX Host 独立新数据库 schema v1
-- 与 ODM-NX Core 运行共用新数据库；不复用旧宿主库、不允许跨旧库外键。
-- 约定：数据库需使用大小写不敏感排序规则（如 SQL Server 默认 Latin1_General_CI_AS），
--       以保证参数名唯一约束与领域层忽略大小写的标识语义一致。

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'odm_nx_host')
BEGIN
    EXEC(N'CREATE SCHEMA [odm_nx_host]');
END
GO

-- Phase 2：全局参数目录（ParamDefinition）
IF OBJECT_ID(N'[odm_nx_host].[param_definitions]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[param_definitions]
    (
        [param_name]      nvarchar(128)  NOT NULL,
        [value_type]      nvarchar(32)   NOT NULL,
        [unit]            nvarchar(64)   NULL,
        [precision]       int            NULL,
        [display_name]    nvarchar(256)  NOT NULL,
        [description]     nvarchar(2000) NULL,
        [allowed_values]  nvarchar(max)  NOT NULL,
        [status]          nvarchar(16)   NOT NULL,
        [created_at_utc]  datetime2      NOT NULL,
        [updated_at_utc]  datetime2      NULL,
        [created_by]      nvarchar(128)  NULL,
        [updated_by]      nvarchar(128)  NULL,
        [row_version]     rowversion     NOT NULL,

        CONSTRAINT [PK_param_definitions] PRIMARY KEY CLUSTERED ([param_name]),
        CONSTRAINT [CK_param_definitions_precision]
            CHECK ([precision] IS NULL OR ([precision] >= 0 AND [precision] <= 28))
    );
END
GO

-- Phase 3：测试项与需求契约（TestItem / RequirementGroup / TestItemParameterRequirement）
IF OBJECT_ID(N'[odm_nx_host].[test_items]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[test_items]
    (
        [test_item_id]    nvarchar(64)   NOT NULL,
        [name_en]         nvarchar(256)  NOT NULL,
        [name_chn]        nvarchar(256)  NOT NULL,
        [description]     nvarchar(2000) NULL,
        [test_group]      nvarchar(32)   NOT NULL,
        [is_feasible]     bit            NOT NULL,
        [status]          nvarchar(32)   NOT NULL,
        [created_at_utc]  datetime2      NOT NULL,
        [updated_at_utc]  datetime2      NULL,
        [created_by]      nvarchar(128)  NULL,
        [updated_by]      nvarchar(128)  NULL,
        [row_version]     rowversion     NOT NULL,

        CONSTRAINT [PK_test_items] PRIMARY KEY CLUSTERED ([test_item_id])
    );
END
GO

IF OBJECT_ID(N'[odm_nx_host].[test_item_requirement_groups]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[test_item_requirement_groups]
    (
        [id]                        uniqueidentifier NOT NULL,
        [group_key]                 nvarchar(64)     NOT NULL,
        [display_name]              nvarchar(256)    NULL,
        [role]                      nvarchar(32)     NOT NULL,
        [activation_condition_json] nvarchar(max)    NULL,
        [required_capabilities]     nvarchar(max)    NOT NULL,
        [test_item_id]              nvarchar(64)     NOT NULL,

        CONSTRAINT [PK_test_item_requirement_groups] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_test_item_requirement_groups_test_items_test_item_id]
            FOREIGN KEY ([test_item_id]) REFERENCES [odm_nx_host].[test_items] ([test_item_id]) ON DELETE CASCADE
    );

    CREATE UNIQUE INDEX [UX_test_item_requirement_groups_test_item_group_key]
        ON [odm_nx_host].[test_item_requirement_groups] ([test_item_id], [group_key]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[test_item_parameter_requirements]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[test_item_parameter_requirements]
    (
        [id]                   uniqueidentifier NOT NULL,
        [param_name]           nvarchar(128)    NOT NULL,
        [is_required]          bit              NOT NULL,
        [missing_policy]       nvarchar(32)     NOT NULL,
        [default_value]        nvarchar(max)    NULL,
        [source_preference]    nvarchar(128)    NULL,
        [is_sealed]            bit              NOT NULL,
        [source_precedence]    nvarchar(max)    NOT NULL,
        [is_eligible_as_condition] bit          NOT NULL,
        [requirement_group_id] uniqueidentifier NOT NULL,

        CONSTRAINT [PK_test_item_parameter_requirements] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_test_item_parameter_requirements_test_item_requirement_groups_requirement_group_id]
            FOREIGN KEY ([requirement_group_id]) REFERENCES [odm_nx_host].[test_item_requirement_groups] ([id]) ON DELETE CASCADE
    );

    CREATE INDEX [IX_test_item_parameter_requirements_param_name]
        ON [odm_nx_host].[test_item_parameter_requirements] ([param_name]);

    CREATE UNIQUE INDEX [UX_test_item_parameter_requirements_group_param_name]
        ON [odm_nx_host].[test_item_parameter_requirements] ([requirement_group_id], [param_name]);
END
GO

-- Phase 4：参数作用域（Standard / StandardFamily / ProcedureProfile 及参数贡献声明）
IF OBJECT_ID(N'[odm_nx_host].[standard_families]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[standard_families]
    (
        [standard_family_id]   nvarchar(64)   NOT NULL,
        [name]                 nvarchar(256)  NOT NULL,
        [description]          nvarchar(2000) NULL,
        [rule_set_ref]         nvarchar(128)  NULL,
        [status]               nvarchar(32)   NOT NULL,
        [provided_capabilities] nvarchar(max) NOT NULL,
        [source_priority]      int            NULL,
        [created_at_utc]       datetime2      NOT NULL,
        [updated_at_utc]       datetime2      NULL,
        [created_by]           nvarchar(128)  NULL,
        [updated_by]           nvarchar(128)  NULL,
        [row_version]          rowversion     NOT NULL,

        CONSTRAINT [PK_standard_families] PRIMARY KEY CLUSTERED ([standard_family_id])
    );
END
GO

IF OBJECT_ID(N'[odm_nx_host].[standards]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[standards]
    (
        [standard_id]          nvarchar(64)   NOT NULL,
        [standard_code]        nvarchar(128)  NOT NULL,
        [name]                 nvarchar(256)  NOT NULL,
        [description]          nvarchar(2000) NULL,
        [family_id]            nvarchar(64)   NULL,
        [rule_set_ref]         nvarchar(128)  NULL,
        [status]               nvarchar(32)   NOT NULL,
        [provided_capabilities] nvarchar(max) NOT NULL,
        [source_priority]      int            NULL,
        [created_at_utc]       datetime2      NOT NULL,
        [updated_at_utc]       datetime2      NULL,
        [created_by]           nvarchar(128)  NULL,
        [updated_by]           nvarchar(128)  NULL,
        [row_version]          rowversion     NOT NULL,

        CONSTRAINT [PK_standards] PRIMARY KEY CLUSTERED ([standard_id])
    );

    CREATE UNIQUE INDEX [UX_standards_standard_code]
        ON [odm_nx_host].[standards] ([standard_code]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[procedure_profiles]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[procedure_profiles]
    (
        [procedure_profile_id]  nvarchar(64)   NOT NULL,
        [name]                  nvarchar(256)  NOT NULL,
        [description]           nvarchar(2000) NULL,
        [rule_set_ref]          nvarchar(128)  NULL,
        [status]                nvarchar(32)   NOT NULL,
        [provided_capabilities] nvarchar(max) NOT NULL,
        [source_priority]       int            NULL,
        [created_at_utc]        datetime2      NOT NULL,
        [updated_at_utc]        datetime2      NULL,
        [created_by]            nvarchar(128)  NULL,
        [updated_by]            nvarchar(128)  NULL,
        [row_version]           rowversion     NOT NULL,

        CONSTRAINT [PK_procedure_profiles] PRIMARY KEY CLUSTERED ([procedure_profile_id])
    );
END
GO

IF OBJECT_ID(N'[odm_nx_host].[standard_parameter_contributions]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[standard_parameter_contributions]
    (
        [id]                  uniqueidentifier NOT NULL,
        [param_name]          nvarchar(128)    NOT NULL,
        [is_default_producer] bit              NOT NULL,
        [priority]            int              NULL,
        [required_inputs]     nvarchar(max)    NOT NULL,
        [is_sealed]           bit              NOT NULL,
        [is_eligible_as_condition] bit         NOT NULL,
        [standard_id]         nvarchar(64)     NOT NULL,

        CONSTRAINT [PK_standard_parameter_contributions] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_standard_parameter_contributions_standards_standard_id]
            FOREIGN KEY ([standard_id]) REFERENCES [odm_nx_host].[standards] ([standard_id]) ON DELETE CASCADE
    );

    CREATE INDEX [IX_standard_parameter_contributions_param_name]
        ON [odm_nx_host].[standard_parameter_contributions] ([param_name]);
    CREATE UNIQUE INDEX [UX_standard_parameter_contributions_standard_param_name]
        ON [odm_nx_host].[standard_parameter_contributions] ([standard_id], [param_name]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[standard_family_parameter_contributions]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[standard_family_parameter_contributions]
    (
        [id]                  uniqueidentifier NOT NULL,
        [param_name]          nvarchar(128)    NOT NULL,
        [is_default_producer] bit              NOT NULL,
        [priority]            int              NULL,
        [required_inputs]     nvarchar(max)    NOT NULL,
        [is_sealed]           bit              NOT NULL,
        [is_eligible_as_condition] bit         NOT NULL,
        [standard_family_id]  nvarchar(64)     NOT NULL,

        CONSTRAINT [PK_standard_family_parameter_contributions] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_standard_family_parameter_contributions_standard_families_standard_family_id]
            FOREIGN KEY ([standard_family_id]) REFERENCES [odm_nx_host].[standard_families] ([standard_family_id]) ON DELETE CASCADE
    );

    CREATE INDEX [IX_standard_family_parameter_contributions_param_name]
        ON [odm_nx_host].[standard_family_parameter_contributions] ([param_name]);
    CREATE UNIQUE INDEX [UX_standard_family_parameter_contributions_family_param_name]
        ON [odm_nx_host].[standard_family_parameter_contributions] ([standard_family_id], [param_name]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[procedure_profile_parameter_contributions]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[procedure_profile_parameter_contributions]
    (
        [id]                  uniqueidentifier NOT NULL,
        [param_name]          nvarchar(128)    NOT NULL,
        [is_default_producer] bit              NOT NULL,
        [priority]            int              NULL,
        [required_inputs]     nvarchar(max)    NOT NULL,
        [is_sealed]           bit              NOT NULL,
        [is_eligible_as_condition] bit         NOT NULL,
        [procedure_profile_id] nvarchar(64)    NOT NULL,

        CONSTRAINT [PK_procedure_profile_parameter_contributions] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_procedure_profile_parameter_contributions_procedure_profiles_procedure_profile_id]
            FOREIGN KEY ([procedure_profile_id]) REFERENCES [odm_nx_host].[procedure_profiles] ([procedure_profile_id]) ON DELETE CASCADE
    );

    CREATE INDEX [IX_procedure_profile_parameter_contributions_param_name]
        ON [odm_nx_host].[procedure_profile_parameter_contributions] ([param_name]);
    CREATE UNIQUE INDEX [UX_procedure_profile_parameter_contributions_profile_param_name]
        ON [odm_nx_host].[procedure_profile_parameter_contributions] ([procedure_profile_id], [param_name]);
END
GO

-- Phase 5：买家、套餐、套餐行与买家 manual 策略
IF OBJECT_ID(N'[odm_nx_host].[buyers]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[buyers]
    (
        [buyer_id]                         nvarchar(64)   NOT NULL,
        [name]                             nvarchar(256)  NOT NULL,
        [description]                      nvarchar(2000) NULL,
        [status]                           nvarchar(32)   NOT NULL,
        [default_package_selection_policy] nvarchar(32)   NOT NULL,
        [created_at_utc]                   datetime2      NOT NULL,
        [updated_at_utc]                   datetime2      NULL,
        [created_by]                       nvarchar(128)  NULL,
        [updated_by]                       nvarchar(128)  NULL,
        [row_version]                      rowversion     NOT NULL,

        CONSTRAINT [PK_buyers] PRIMARY KEY CLUSTERED ([buyer_id])
    );
END
GO

IF OBJECT_ID(N'[odm_nx_host].[buyer_packages]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[buyer_packages]
    (
        [id]          uniqueidentifier NOT NULL,
        [package_id]  nvarchar(64)     NOT NULL,
        [menu_name]   nvarchar(256)    NULL,
        [package_code] nvarchar(64)    NULL,
        [version]     nvarchar(64)     NOT NULL,
        [status]      nvarchar(32)     NOT NULL,
        [buyer_id]    nvarchar(64)     NOT NULL,

        CONSTRAINT [PK_buyer_packages] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_buyer_packages_buyers_buyer_id]
            FOREIGN KEY ([buyer_id]) REFERENCES [odm_nx_host].[buyers] ([buyer_id]) ON DELETE CASCADE
    );

    CREATE UNIQUE INDEX [UX_buyer_packages_buyer_package_id]
        ON [odm_nx_host].[buyer_packages] ([buyer_id], [package_id]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[buyer_package_lines]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[buyer_package_lines]
    (
        [id]                 uniqueidentifier NOT NULL,
        [line_id]            nvarchar(64)     NOT NULL,
        [test_item_id]       nvarchar(64)     NULL,
        [standard_family_id] nvarchar(64)     NULL,
        [standard_id]        nvarchar(64)     NULL,
        [rule_set_ref]       nvarchar(128)    NULL,
        [priority]           int              NULL,
        [is_default]         bit              NOT NULL,
        [description]        nvarchar(2000)   NULL,
        [capability_bindings] nvarchar(max)   NOT NULL,
        [buyer_package_id]   uniqueidentifier NOT NULL,

        CONSTRAINT [PK_buyer_package_lines] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_buyer_package_lines_buyer_packages_buyer_package_id]
            FOREIGN KEY ([buyer_package_id]) REFERENCES [odm_nx_host].[buyer_packages] ([id]) ON DELETE CASCADE
    );

    CREATE UNIQUE INDEX [UX_buyer_package_lines_package_line_id]
        ON [odm_nx_host].[buyer_package_lines] ([buyer_package_id], [line_id]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[buyer_manual_policies]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[buyer_manual_policies]
    (
        [id]                uniqueidentifier NOT NULL,
        [policy_key]        nvarchar(64)     NOT NULL,
        [policy_type]       nvarchar(32)     NOT NULL,
        [rule_set_ref]      nvarchar(128)    NOT NULL,
        [target_scope]      nvarchar(128)    NULL,
        [target_parameters] nvarchar(max)    NOT NULL,
        [is_enabled]        bit              NOT NULL,
        [buyer_id]          nvarchar(64)     NOT NULL,

        CONSTRAINT [PK_buyer_manual_policies] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_buyer_manual_policies_buyers_buyer_id]
            FOREIGN KEY ([buyer_id]) REFERENCES [odm_nx_host].[buyers] ([buyer_id]) ON DELETE CASCADE
    );

    CREATE UNIQUE INDEX [UX_buyer_manual_policies_buyer_policy_key]
        ON [odm_nx_host].[buyer_manual_policies] ([buyer_id], [policy_key]);
END
GO

-- ============================================================
-- Phase 6: RuleSetPublication / TestItemStandardBinding /
--          RequirementPolicy / ApplicabilityPolicy
-- ============================================================

IF OBJECT_ID(N'[odm_nx_host].[rule_set_publications]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[rule_set_publications]
    (
        [id]                 uniqueidentifier NOT NULL,
        [scope_type]         nvarchar(32)     NOT NULL,
        [scope_key]          nvarchar(128)    NOT NULL,
        [version]            nvarchar(64)     NOT NULL,
        [schema_version]     nvarchar(32)     NOT NULL,
        [reference]          nvarchar(256)    NOT NULL,
        [rule_set_json]      nvarchar(max)    NOT NULL,
        [content_hash]       nvarchar(64)     NOT NULL,
        [status]             nvarchar(32)     NOT NULL,
        [published_at_utc]   datetime2        NULL,
        [published_by]       nvarchar(128)    NULL,
        [activated_at_utc]   datetime2        NULL,
        [activated_by]       nvarchar(128)    NULL,
        [created_at_utc]     datetime2        NOT NULL,
        [updated_at_utc]     datetime2        NULL,
        [created_by]         nvarchar(128)    NULL,
        [updated_by]         nvarchar(128)    NULL,
        [row_version]        rowversion       NOT NULL,

        CONSTRAINT [PK_rule_set_publications] PRIMARY KEY CLUSTERED ([id])
    );

    CREATE UNIQUE INDEX [UX_rule_set_publications_reference]
        ON [odm_nx_host].[rule_set_publications] ([reference]);

    CREATE INDEX [IX_rule_set_publications_scope_status]
        ON [odm_nx_host].[rule_set_publications] ([scope_type], [scope_key], [status]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[test_item_standard_bindings]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[test_item_standard_bindings]
    (
        [id]                    uniqueidentifier NOT NULL,
        [test_item_id]          nvarchar(64)     NOT NULL,
        [standard_id]           nvarchar(64)     NULL,
        [standard_family_id]    nvarchar(64)     NULL,
        [supplement_rule_set_ref] nvarchar(128)  NULL,
        [producer_preference]   nvarchar(128)    NULL,
        [priority]              int              NULL,
        [status]                nvarchar(32)     NOT NULL,
        [effective_date_utc]    datetime2        NULL,
        [capability_bindings]   nvarchar(max)    NOT NULL,
        [created_at_utc]        datetime2        NOT NULL,
        [updated_at_utc]        datetime2        NULL,
        [created_by]            nvarchar(128)    NULL,
        [updated_by]            nvarchar(128)    NULL,
        [row_version]           rowversion       NOT NULL,

        CONSTRAINT [PK_test_item_standard_bindings] PRIMARY KEY CLUSTERED ([id])
    );

    CREATE INDEX [IX_test_item_standard_bindings_test_item_id]
        ON [odm_nx_host].[test_item_standard_bindings] ([test_item_id]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[test_item_standard_binding_requirements]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[test_item_standard_binding_requirements]
    (
        [id]                uniqueidentifier NOT NULL,
        [param_name]        nvarchar(128)    NOT NULL,
        [is_required]       bit              NOT NULL,
        [missing_policy]    nvarchar(32)     NOT NULL,
        [default_value]     nvarchar(max)    NULL,
        [source_preference] nvarchar(128)    NULL,
        [is_sealed]         bit              NOT NULL,
        [source_precedence] nvarchar(max)    NOT NULL,
        [is_eligible_as_condition] bit      NOT NULL,
        [binding_id]        uniqueidentifier NOT NULL,

        CONSTRAINT [PK_test_item_standard_binding_requirements] PRIMARY KEY CLUSTERED ([id]),
        CONSTRAINT [FK_test_item_standard_binding_requirements_bindings_binding_id]
            FOREIGN KEY ([binding_id]) REFERENCES [odm_nx_host].[test_item_standard_bindings] ([id]) ON DELETE CASCADE
    );

    CREATE UNIQUE INDEX [UX_binding_requirements_binding_param_name]
        ON [odm_nx_host].[test_item_standard_binding_requirements] ([binding_id], [param_name]);

    CREATE INDEX [IX_binding_requirements_param_name]
        ON [odm_nx_host].[test_item_standard_binding_requirements] ([param_name]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[requirement_policies]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[requirement_policies]
    (
        [id]                      uniqueidentifier NOT NULL,
        [policy_key]              nvarchar(64)     NOT NULL,
        [scope_type]              nvarchar(32)     NOT NULL,
        [scope_key]               nvarchar(128)    NOT NULL,
        [rule_set_publication_id] uniqueidentifier NOT NULL,
        [is_enabled]              bit              NOT NULL,
        [status]                  nvarchar(32)     NOT NULL,
        [created_at_utc]          datetime2        NOT NULL,
        [updated_at_utc]          datetime2        NULL,
        [created_by]              nvarchar(128)    NULL,
        [updated_by]              nvarchar(128)    NULL,
        [row_version]             rowversion       NOT NULL,

        CONSTRAINT [PK_requirement_policies] PRIMARY KEY CLUSTERED ([id])
    );

    CREATE UNIQUE INDEX [UX_requirement_policies_scope_key]
        ON [odm_nx_host].[requirement_policies] ([scope_type], [scope_key], [policy_key]);

    CREATE INDEX [IX_requirement_policies_publication_id]
        ON [odm_nx_host].[requirement_policies] ([rule_set_publication_id]);
END
GO

IF OBJECT_ID(N'[odm_nx_host].[applicability_policies]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[applicability_policies]
    (
        [id]            uniqueidentifier NOT NULL,
        [policy_key]    nvarchar(64)     NOT NULL,
        [scope_type]    nvarchar(32)     NOT NULL,
        [scope_key]     nvarchar(128)    NOT NULL,
        [target_type]   nvarchar(32)     NOT NULL,
        [target_key]    nvarchar(128)    NULL,
        [condition_json] nvarchar(max)   NOT NULL,
        [outcome]       nvarchar(32)     NOT NULL,
        [reason_code]   nvarchar(64)     NOT NULL,
        [reason_text]   nvarchar(1000)   NULL,
        [version]       nvarchar(64)     NOT NULL,
        [status]        nvarchar(32)     NOT NULL,
        [created_at_utc] datetime2       NOT NULL,
        [updated_at_utc] datetime2       NULL,
        [created_by]    nvarchar(128)    NULL,
        [updated_by]    nvarchar(128)    NULL,
        [row_version]   rowversion       NOT NULL,

        CONSTRAINT [PK_applicability_policies] PRIMARY KEY CLUSTERED ([id])
    );

    CREATE UNIQUE INDEX [UX_applicability_policies_scope_key_version]
        ON [odm_nx_host].[applicability_policies] ([scope_type], [scope_key], [policy_key], [version]);
END
GO

-- ============================================================
-- Phase 8 Authoring: rule_set_authoring_documents
-- ============================================================

IF OBJECT_ID(N'[odm_nx_host].[rule_set_authoring_documents]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[rule_set_authoring_documents]
    (
        [id]                      uniqueidentifier NOT NULL,
        [rule_set_publication_id] uniqueidentifier NOT NULL,
        [source_format]           nvarchar(32)     NOT NULL,
        [source_text]             nvarchar(max)    NOT NULL,
        [template_text]           nvarchar(max)    NULL,
        [source_schema_version]   nvarchar(64)     NOT NULL,
        [compiler_version]        nvarchar(64)     NOT NULL,
        [created_at_utc]          datetime2        NOT NULL,
        [updated_at_utc]          datetime2        NULL,
        [created_by]              nvarchar(128)    NULL,
        [updated_by]              nvarchar(128)    NULL,
        [row_version]             rowversion       NOT NULL,

        CONSTRAINT [PK_rule_set_authoring_documents] PRIMARY KEY CLUSTERED ([id])
    );

    CREATE UNIQUE INDEX [UX_rule_set_authoring_documents_publication_id]
        ON [odm_nx_host].[rule_set_authoring_documents] ([rule_set_publication_id]);
END
GO

-- ============================================================
-- Phase 8 P8-06: 中性运行记录 evaluation_runs
-- ============================================================

IF OBJECT_ID(N'[odm_nx_host].[evaluation_runs]', N'U') IS NULL
BEGIN
    CREATE TABLE [odm_nx_host].[evaluation_runs]
    (
        [run_id]                 uniqueidentifier NOT NULL,
        [test_item_id]           nvarchar(64)     NOT NULL,
        [buyer_id]               nvarchar(64)     NULL,
        [standard_ids_json]      nvarchar(max)    NOT NULL,
        [outcome]                nvarchar(32)     NOT NULL,
        [validation_status]      nvarchar(32)     NOT NULL,
        [requires_manual_review] bit              NOT NULL,
        [external_reference]     nvarchar(256)    NULL,
        [record_version]         nvarchar(32)     NOT NULL,
        [request_json]           nvarchar(max)    NOT NULL,
        [result_json]            nvarchar(max)    NOT NULL,
        [trace_truncated]        bit              NOT NULL,
        [evaluated_at_utc]       datetime2        NOT NULL,
        [stored_at_utc]          datetime2        NOT NULL,

        CONSTRAINT [PK_evaluation_runs] PRIMARY KEY CLUSTERED ([run_id])
    );

    CREATE INDEX [IX_evaluation_runs_test_item_id]
        ON [odm_nx_host].[evaluation_runs] ([test_item_id]);
    CREATE INDEX [IX_evaluation_runs_buyer_id]
        ON [odm_nx_host].[evaluation_runs] ([buyer_id]);
    CREATE INDEX [IX_evaluation_runs_external_reference]
        ON [odm_nx_host].[evaluation_runs] ([external_reference]);
    CREATE INDEX [IX_evaluation_runs_evaluated_at_utc]
        ON [odm_nx_host].[evaluation_runs] ([evaluated_at_utc]);
    CREATE INDEX [IX_evaluation_runs_validation_review]
        ON [odm_nx_host].[evaluation_runs] ([validation_status], [requires_manual_review]);
END
GO
