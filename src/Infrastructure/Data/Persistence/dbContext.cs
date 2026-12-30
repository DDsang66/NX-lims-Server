using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

public partial class dbContext : DbContext
{
    public dbContext(DbContextOptions<dbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Aatcc201Config> Aatcc201Configs { get; set; }

    public virtual DbSet<AbrasionFwConstantRecord> AbrasionFwConstantRecords { get; set; }

    public virtual DbSet<BasicBuyer> BasicBuyers { get; set; }

    public virtual DbSet<BasicBuyerMenu> BasicBuyerMenus { get; set; }

    public virtual DbSet<BasicFormula> BasicFormulas { get; set; }

    public virtual DbSet<BasicItem> BasicItems { get; set; }

    public virtual DbSet<BasicMenuItem> BasicMenuItems { get; set; }

    public virtual DbSet<BasicParam> BasicParams { get; set; }

    public virtual DbSet<BasicParamRule> BasicParamRules { get; set; }

    public virtual DbSet<BasicParamStructure> BasicParamStructures { get; set; }

    public virtual DbSet<BasicStandard> BasicStandards { get; set; }

    public virtual DbSet<BasicStandardFamily> BasicStandardFamilies { get; set; }

    public virtual DbSet<StandardPdfVersion> StandardPdfVersions { get; set; }

    public virtual DbSet<StandardPdfClause> StandardPdfClauses { get; set; }

    public virtual DbSet<StandardPdfClauseCase> StandardPdfClauseCases { get; set; }

    public virtual DbSet<CheckList> CheckLists { get; set; }

    public virtual DbSet<CheckListItem> CheckListItems { get; set; }

    public virtual DbSet<Composition> Compositions { get; set; }

    public virtual DbSet<ConditionPool> ConditionPools { get; set; }

    public virtual DbSet<DataSheet> DataSheets { get; set; }

    public virtual DbSet<DataSheetBatch> DataSheetBatches { get; set; }

    public virtual DbSet<FormulaBuyer> FormulaBuyers { get; set; }

    public virtual DbSet<FormulaStandardfamily> FormulaStandardfamilies { get; set; }

    public virtual DbSet<MmtCalibrationConfig> MmtCalibrationConfigs { get; set; }

    public virtual DbSet<MmtCurvePoint> MmtCurvePoints { get; set; }

    public virtual DbSet<MmtSpecimen> MmtSpecimen { get; set; }

    public virtual DbSet<MmtTest> MmtTests { get; set; }

    public virtual DbSet<OutboxEntry> OutboxEntries { get; set; }

    public virtual DbSet<ParamsturctureBuyer> ParamsturctureBuyers { get; set; }

    public virtual DbSet<ParamsturctureStandardfamily> ParamsturctureStandardfamilies { get; set; }

    public virtual DbSet<PhysicalWeightRecord> PhysicalWeightRecords { get; set; }

    public virtual DbSet<SysUser> SysUsers { get; set; }

    public virtual DbSet<Template> Templates { get; set; }

    public virtual DbSet<TemplateStructure> TemplateStructures { get; set; }

    public virtual DbSet<TestConditionTextTemplate> TestConditionTextTemplates { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseCollation("Chinese_PRC_CI_AS");

        modelBuilder.Entity<Aatcc201Config>(entity =>
        {
            entity.ToTable("aatcc201_config");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.D)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("d");
            entity.Property(e => e.FlatPoint).HasColumnName("flat_point");
            entity.Property(e => e.I)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("i");
            entity.Property(e => e.MachineNo)
                .HasMaxLength(50)
                .HasColumnName("machine_no");
            entity.Property(e => e.P)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("p");
            entity.Property(e => e.SetTemp)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("set_temp");
            entity.Property(e => e.SlopeContinueNo).HasColumnName("slope_continue_no");
            entity.Property(e => e.SlopeContinueTemp)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("slope_continue_temp");
            entity.Property(e => e.SlopeDgNo).HasColumnName("slope_dg_no");
            entity.Property(e => e.SlopePoint).HasColumnName("slope_point");
            entity.Property(e => e.TempBoard1)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("temp_board1");
            entity.Property(e => e.TempBoard1X)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("temp_board1_x");
            entity.Property(e => e.TempBoard2)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("temp_board2");
            entity.Property(e => e.TempBoard2X)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("temp_board2_x");
            entity.Property(e => e.TempHw1)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("temp_hw1");
            entity.Property(e => e.TempHw2)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("temp_hw2");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("datetime")
                .HasColumnName("updated_at");
            entity.Property(e => e.UpdatedBy)
                .HasMaxLength(50)
                .HasColumnName("updated_by");
            entity.Property(e => e.Wind1)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("wind1");
            entity.Property(e => e.Wind2)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("wind2");
        });

        modelBuilder.Entity<AbrasionFwConstantRecord>(entity =>
        {
            entity.HasKey(e => e.ConstantRecordId);

            entity.ToTable("abrasion_fw_constant_record");

            entity.Property(e => e.ConstantRecordId).HasColumnName("constant_record_id");
            entity.Property(e => e.ModifiedAt)
                .HasColumnType("datetime")
                .HasColumnName("modified_at");
            entity.Property(e => e.Modifier)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("modifier");
            entity.Property(e => e.Reason)
                .HasColumnType("text")
                .HasColumnName("reason");
            entity.Property(e => e.Type)
                .HasMaxLength(5)
                .HasColumnName("type");
            entity.Property(e => e.Value).HasColumnName("value");
        });

        modelBuilder.Entity<BasicBuyer>(entity =>
        {
            entity.HasKey(e => e.BuyerCode);

            entity.ToTable("basic_buyer");

            entity.Property(e => e.BuyerCode)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("buyer_code");
            entity.Property(e => e.BuyerName)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("buyer_name");
            entity.Property(e => e.Country)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("country");
            entity.Property(e => e.IsIndividualTraveler).HasColumnName("is_individual_traveler");
            entity.Property(e => e.Remark)
                .HasMaxLength(200)
                .IsUnicode(false)
                .HasColumnName("remark");
            entity.Property(e => e.SampleStorageDate).HasColumnName("sample_storage_date");
        });

        modelBuilder.Entity<BasicBuyerMenu>(entity =>
        {
            entity.HasKey(e => e.MenuId);

            entity.ToTable("basic_buyer_menu");

            entity.Property(e => e.MenuId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("menu_id");
            entity.Property(e => e.BuyerCode)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("buyer_code");
            entity.Property(e => e.MenuName)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("menu_name");
            entity.Property(e => e.Remark)
                .HasColumnType("text")
                .HasColumnName("remark");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.UploadTime)
                .HasColumnType("datetime")
                .HasColumnName("upload_time");
        });

        modelBuilder.Entity<BasicFormula>(entity =>
        {
            entity.HasKey(e => e.FormulaId).HasName("PK_formula");

            entity.ToTable("basic_formula");

            entity.Property(e => e.FormulaId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("formula_id");
            entity.Property(e => e.ConditionFields)
                .HasColumnType("text")
                .HasColumnName("condition_fields");
            entity.Property(e => e.Description)
                .HasColumnType("text")
                .HasColumnName("description");
            entity.Property(e => e.EffectiveDate)
                .HasColumnType("datetime")
                .HasColumnName("effective_date");
            entity.Property(e => e.EngineLayer).HasColumnName("engine_layer");
            entity.Property(e => e.ExpressionTemplate)
                .HasColumnType("text")
                .HasColumnName("expression_template");
            entity.Property(e => e.IsActive).HasColumnName("is_active");
            entity.Property(e => e.Name)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("name");
            entity.Property(e => e.ParamName)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("param_name");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<BasicItem>(entity =>
        {
            entity.HasKey(e => e.IdItem);

            entity.ToTable("basic_item");

            entity.Property(e => e.IdItem)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("id_item");
            entity.Property(e => e.Description)
                .HasMaxLength(200)
                .IsUnicode(false)
                .HasColumnName("description");
            entity.Property(e => e.IsFeasible).HasColumnName("is_feasible");
            entity.Property(e => e.ItemNameChn)
                .HasMaxLength(150)
                .IsUnicode(false)
                .HasColumnName("item_name_chn");
            entity.Property(e => e.ItemNameEn)
                .HasMaxLength(150)
                .IsUnicode(false)
                .HasColumnName("item_name_en");
            entity.Property(e => e.ParamRequireDenfinition)
                .HasColumnType("text")
                .HasColumnName("param_require_denfinition");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.TestGroup).HasColumnName("test_group");
        });

        modelBuilder.Entity<BasicMenuItem>(entity =>
        {
            entity.ToTable("basic_menu_item");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.BuyerModifiedGroup)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("buyer_modified_group");
            entity.Property(e => e.BuyerModifiedTestItem)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("buyer_modified_test_item");
            entity.Property(e => e.BuyerModifiedTestMethod)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("buyer_modified_test_method");
            entity.Property(e => e.BuyerOwnName)
                .HasMaxLength(100)
                .IsUnicode(false)
                .HasColumnName("buyer_own_name");
            entity.Property(e => e.MenuId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("menu_id");
            entity.Property(e => e.Requirement)
                .HasColumnType("text")
                .HasColumnName("requirement");
            entity.Property(e => e.StandardId)
                .HasMaxLength(500)
                .IsUnicode(false)
                .HasColumnName("standard_id");
            entity.Property(e => e.TestItemId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("test_item_id");
        });

        modelBuilder.Entity<BasicParam>(entity =>
        {
            entity.HasKey(e => e.IdParam);

            entity.ToTable("basic_param");

            entity.Property(e => e.IdParam)
                .ValueGeneratedNever()
                .HasColumnName("id_param");
            entity.Property(e => e.IndexItem)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("index_item");
            entity.Property(e => e.IndexSmapleInfo)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("index_smaple_info");
            entity.Property(e => e.IndexStandardCode)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("index_standard_code");
            entity.Property(e => e.Param).HasColumnName("param");
            entity.Property(e => e.TestGroup)
                .HasMaxLength(10)
                .IsUnicode(false)
                .HasColumnName("test_group");
        });

        modelBuilder.Entity<BasicParamRule>(entity =>
        {
            entity.HasKey(e => e.RuleId);

            entity.ToTable("basic_param_rule");

            entity.Property(e => e.RuleId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("rule_id");
            entity.Property(e => e.ConditionPattern)
                .HasColumnType("text")
                .HasColumnName("condition_pattern");
            entity.Property(e => e.DefaultValue)
                .HasMaxLength(255)
                .IsUnicode(false)
                .HasColumnName("default_value");
            entity.Property(e => e.EngineLayer).HasColumnName("engine_layer");
            entity.Property(e => e.FormulaId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("formula_id");
            entity.Property(e => e.IsActive).HasColumnName("is_active");
            entity.Property(e => e.ParamName)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("param_name");
            entity.Property(e => e.ParamStructureId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("param_structure_id");
            entity.Property(e => e.Priority).HasColumnName("priority");
            entity.Property(e => e.StopOnMatch).HasColumnName("stop_on_match");
        });

        modelBuilder.Entity<BasicParamStructure>(entity =>
        {
            entity.HasKey(e => e.ParamStructureId).HasName("PK_basic_param_schema");

            entity.ToTable("basic_param_structure");

            entity.Property(e => e.ParamStructureId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("param_structure_id");
            entity.Property(e => e.AllowedValue)
                .HasColumnType("text")
                .HasColumnName("allowed_value");
            entity.Property(e => e.EffectiveDate)
                .HasColumnType("datetime")
                .HasColumnName("effective_date");
            entity.Property(e => e.EngineLayer).HasColumnName("engine_layer");
            entity.Property(e => e.FormulaId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("formula_id");
            entity.Property(e => e.IsEligibleAsCondition).HasColumnName("is_eligible_as_condition");
            entity.Property(e => e.ParamName)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("param_name");
            entity.Property(e => e.Schema)
                .HasColumnType("text")
                .HasColumnName("schema");
            entity.Property(e => e.Status).HasColumnName("status");
        });

        modelBuilder.Entity<BasicStandard>(entity =>
        {
            entity.HasKey(e => e.IdStandard);

            entity.ToTable("basic_standard");

            entity.Property(e => e.IdStandard)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("id_standard");
            entity.Property(e => e.StandardCode)
                .HasMaxLength(100)
                .IsUnicode(false)
                .HasColumnName("standard_code");
            entity.Property(e => e.StandardCodeNameChn)
                .HasMaxLength(150)
                .IsUnicode(false)
                .HasColumnName("standard_code_name_chn");
            entity.Property(e => e.StandardCodeNameEn)
                .HasMaxLength(150)
                .IsUnicode(false)
                .HasColumnName("standard_code_name_en");
            entity.Property(e => e.StandardFamilyCodeId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("standard_family_code_id");
            entity.Property(e => e.Status).HasColumnName("status");
        });

        modelBuilder.Entity<BasicStandardFamily>(entity =>
        {
            entity.HasKey(e => e.IdStandardFamily);

            entity.ToTable("basic_standard_family");

            entity.Property(e => e.IdStandardFamily)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("id_standard_family");
            entity.Property(e => e.EffectiveDate)
                .HasColumnType("datetime")
                .HasColumnName("effective_date");
            entity.Property(e => e.StandardFamilyCode)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("standard_family_code");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<CheckList>(entity =>
        {
            entity.ToTable("check_list");

            entity.Property(e => e.CheckListId)
                .ValueGeneratedNever()
                .HasColumnName("check_list_id");
            entity.Property(e => e.CreatedTime)
                .HasColumnType("datetime")
                .HasColumnName("created_time");
            entity.Property(e => e.OrderId)
                .HasMaxLength(50)
                .HasColumnName("order_id");
            entity.Property(e => e.Remark)
                .HasMaxLength(250)
                .IsUnicode(false)
                .HasColumnName("remark");
            entity.Property(e => e.Status).HasColumnName("status");
        });

        modelBuilder.Entity<CheckListItem>(entity =>
        {
            entity.ToTable("check_list_item");

            entity.Property(e => e.CheckListItemId)
                .ValueGeneratedNever()
                .HasColumnName("check_list_item_id");
            entity.Property(e => e.BuyerModifiedTestItem)
                .HasMaxLength(100)
                .IsUnicode(false)
                .HasColumnName("buyer_modified_test_item");
            entity.Property(e => e.BuyerModifiedTestStandard)
                .HasMaxLength(100)
                .IsUnicode(false)
                .HasColumnName("buyer_modified_test_standard");
            entity.Property(e => e.CheckListId).HasColumnName("check_list_id");
            entity.Property(e => e.Requirement)
                .HasColumnType("text")
                .HasColumnName("requirement");
            entity.Property(e => e.Samples)
                .HasColumnType("text")
                .HasColumnName("samples");
            entity.Property(e => e.StandardId)
                .HasMaxLength(500)
                .IsUnicode(false)
                .HasColumnName("standard_id");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.TestGroup).HasColumnName("test_group");
            entity.Property(e => e.TestItemId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("test_item_id");
            entity.Property(e => e.TestPointParams)
                .HasColumnType("text")
                .HasColumnName("test_point_params");
        });

        modelBuilder.Entity<Composition>(entity =>
        {
            entity.HasKey(e => e.IdComposition);

            entity.ToTable("composition");

            entity.Property(e => e.IdComposition)
                .ValueGeneratedNever()
                .HasColumnName("id_composition");
            entity.Property(e => e.CompositionNameChn)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("composition_name_chn");
            entity.Property(e => e.CompositionNameEn)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("composition_name_en");
            entity.Property(e => e.PrimaryCategoryChn)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("primary_category_chn");
            entity.Property(e => e.PrimaryCategoryEn)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("primary_category_en");
            entity.Property(e => e.SecondaryClassificationChn)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("secondary_classification_chn");
            entity.Property(e => e.SecondaryClassificationEn)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("secondary_classification_en");
            entity.Property(e => e.TertiaryClassificationChn)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("tertiary_classification_chn");
            entity.Property(e => e.TertiaryClassificationEn)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("tertiary_classification_en");
        });

        modelBuilder.Entity<ConditionPool>(entity =>
        {
            entity.ToTable("condition_pool");

            entity.Property(e => e.ConditionPoolId)
                .ValueGeneratedNever()
                .HasColumnName("condition_pool_id");
            entity.Property(e => e.CheckListId).HasColumnName("check_list_id");
            entity.Property(e => e.Conditions)
                .HasColumnType("text")
                .HasColumnName("conditions");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("datetime")
                .HasColumnName("created_at");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.TestPoints)
                .HasColumnType("text")
                .HasColumnName("test_points");
        });

        modelBuilder.Entity<DataSheet>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("pk_data_sheets");

            entity.ToTable("data_sheets");

            entity.HasIndex(e => e.BatchId, "ix_data_sheets_batch_id");

            entity.HasIndex(e => e.CheckListId, "ix_data_sheets_check_list_id");

            entity.HasIndex(e => new { e.Status, e.CreateTime }, "ix_data_sheets_status_create_time");

            entity.HasIndex(e => new { e.CheckListId, e.TestItemId, e.ModelIndex }, "ux_data_sheets_check_list_item_index").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.BatchId).HasColumnName("batch_id");
            entity.Property(e => e.CheckListId).HasColumnName("check_list_id");
            entity.Property(e => e.ContactTemplateUrl)
                .HasMaxLength(512)
                .HasColumnName("contact_template_url");
            entity.Property(e => e.CreateTime).HasColumnName("create_time");
            entity.Property(e => e.EditorVersion).HasColumnName("editor_version");
            entity.Property(e => e.ErrorMessage)
                .HasMaxLength(2000)
                .HasColumnName("error_message");
            entity.Property(e => e.LastCallbackUrl)
                .IsUnicode(false)
                .HasColumnName("last_callback_url");
            entity.Property(e => e.ModelIndex).HasColumnName("model_index");
            entity.Property(e => e.ModelKey)
                .HasMaxLength(128)
                .HasColumnName("model_key");
            entity.Property(e => e.ModelSnapshot).HasColumnName("model_snapshot");
            entity.Property(e => e.ReportNumber)
                .HasMaxLength(64)
                .HasColumnName("report_number");
            entity.Property(e => e.RetryCount).HasColumnName("retry_count");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.TestItemId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("test_item_id");
            entity.Property(e => e.UpdateTime).HasColumnName("update_time");
            entity.Property(e => e.Url)
                .HasMaxLength(512)
                .HasDefaultValue("")
                .HasColumnName("url");
            entity.Property(e => e.Version)
                .HasMaxLength(32)
                .HasDefaultValue("v1.0")
                .HasColumnName("version");

            entity.HasOne(d => d.Batch).WithMany(p => p.DataSheets)
                .HasForeignKey(d => d.BatchId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_data_sheets_data_sheet_batches");

            entity.HasOne(d => d.CheckList).WithMany(p => p.DataSheets)
                .HasForeignKey(d => d.CheckListId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_data_sheets_check_lists");
        });

        modelBuilder.Entity<DataSheetBatch>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("pk_data_sheet_batches");

            entity.ToTable("data_sheet_batches");

            entity.HasIndex(e => e.CheckListId, "ix_data_sheet_batches_check_list_id");

            entity.HasIndex(e => new { e.CheckListId, e.Status }, "ix_data_sheet_batches_check_list_id_status");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CheckListId).HasColumnName("check_list_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.MergedPdfUrl)
                .HasMaxLength(512)
                .HasColumnName("merged_pdf_url");
            entity.Property(e => e.ReportNo)
                .HasMaxLength(64)
                .HasColumnName("report_no");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.TemplateUrl)
                .HasMaxLength(512)
                .HasColumnName("template_url");
            entity.Property(e => e.Total).HasColumnName("total");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne(d => d.CheckList).WithMany(p => p.DataSheetBatches)
                .HasForeignKey(d => d.CheckListId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_data_sheet_batches_check_lists");
        });

        modelBuilder.Entity<FormulaBuyer>(entity =>
        {
            entity.ToTable("formula_buyer");

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.BuyerId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("buyer_id");
            entity.Property(e => e.FormulaId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("formula_id");
        });

        modelBuilder.Entity<FormulaStandardfamily>(entity =>
        {
            entity.ToTable("formula_standardfamily");

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.FormulaId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("formula_id");
            entity.Property(e => e.IdStandardFamily)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("id_standard_family");

            entity.HasOne(d => d.Formula).WithMany(p => p.FormulaStandardfamilies)
                .HasForeignKey(d => d.FormulaId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_formula_standardfamily_basic_formula");

            entity.HasOne(d => d.IdStandardFamilyNavigation).WithMany(p => p.FormulaStandardfamilies)
                .HasForeignKey(d => d.IdStandardFamily)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_formula_standardfamily_basic_standard_family");
        });

        modelBuilder.Entity<MmtCalibrationConfig>(entity =>
        {
            entity.ToTable("mmt_calibration_config");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.BottomCoefficient).HasColumnName("bottom_coefficient");
            entity.Property(e => e.TopCoefficient).HasColumnName("top_coefficient");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.UpdatedBy)
                .HasMaxLength(50)
                .HasColumnName("updated_by");
        });

        modelBuilder.Entity<MmtCurvePoint>(entity =>
        {
            entity.HasKey(e => new { e.TestId, e.SpecimenNo, e.Surface, e.PointIndex });

            entity.ToTable("mmt_curve_point");

            entity.Property(e => e.TestId).HasColumnName("test_id");
            entity.Property(e => e.SpecimenNo).HasColumnName("specimen_no");
            entity.Property(e => e.Surface).HasColumnName("surface");
            entity.Property(e => e.PointIndex).HasColumnName("point_index");
            entity.Property(e => e.R1).HasColumnName("r1");
            entity.Property(e => e.R2).HasColumnName("r2");
            entity.Property(e => e.R3).HasColumnName("r3");
            entity.Property(e => e.R4).HasColumnName("r4");
            entity.Property(e => e.R5).HasColumnName("r5");
            entity.Property(e => e.R6).HasColumnName("r6");
            entity.Property(e => e.Radius).HasColumnName("radius");
            entity.Property(e => e.TimeSec).HasColumnName("time_sec");

            entity.HasOne(d => d.Test).WithMany(p => p.MmtCurvePoints)
                .HasForeignKey(d => d.TestId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_mmt_curve_point_mmt_test");
        });

        modelBuilder.Entity<MmtSpecimen>(entity =>
        {
            entity.ToTable("mmt_specimen");

            entity.HasIndex(e => new { e.TestId, e.SpecimenNo }, "UX_mmt_specimen_test_specimen").IsUnique();

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Aopi).HasColumnName("aopi");
            entity.Property(e => e.ArBottom).HasColumnName("ar_bottom");
            entity.Property(e => e.ArTop).HasColumnName("ar_top");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(sysutcdatetime())")
                .HasColumnName("created_at");
            entity.Property(e => e.MwrBottom).HasColumnName("mwr_bottom");
            entity.Property(e => e.MwrTop).HasColumnName("mwr_top");
            entity.Property(e => e.Ommc).HasColumnName("ommc");
            entity.Property(e => e.SpecimenNo).HasColumnName("specimen_no");
            entity.Property(e => e.SsBottom).HasColumnName("ss_bottom");
            entity.Property(e => e.SsTop).HasColumnName("ss_top");
            entity.Property(e => e.TestId).HasColumnName("test_id");
            entity.Property(e => e.WtBottom).HasColumnName("wt_bottom");
            entity.Property(e => e.WtTop).HasColumnName("wt_top");

            entity.HasOne(d => d.MmtTest).WithMany(p => p.MmtSpecimen)
                .HasForeignKey(d => d.TestId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_mmt_specimen_mmt_test");
        });

        modelBuilder.Entity<MmtTest>(entity =>
        {
            entity.ToTable("mmt_test");

            entity.HasIndex(e => e.TestDate, "IX_mmt_test_test_date").IsDescending();

            entity.HasIndex(e => new { e.SourceSystem, e.LegacySid }, "UX_mmt_test_source_legacy")
                .IsUnique()
                .HasFilter("([legacy_sid] IS NOT NULL)");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.BottomCoefficient).HasColumnName("bottom_coefficient");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(sysutcdatetime())")
                .HasColumnName("created_at");
            entity.Property(e => e.CreatedBy)
                .HasMaxLength(50)
                .HasColumnName("created_by");
            entity.Property(e => e.EquipmentModel)
                .HasMaxLength(50)
                .HasColumnName("equipment_model");
            entity.Property(e => e.Humidity).HasColumnName("humidity");
            entity.Property(e => e.LegacySid).HasColumnName("legacy_sid");
            entity.Property(e => e.Material)
                .HasMaxLength(100)
                .HasColumnName("material");
            entity.Property(e => e.MetricsSource)
                .HasMaxLength(20)
                .HasDefaultValue("computed")
                .HasColumnName("metrics_source");
            entity.Property(e => e.Operator)
                .HasMaxLength(50)
                .HasColumnName("operator");
            entity.Property(e => e.RecordName)
                .HasMaxLength(100)
                .HasColumnName("record_name");
            entity.Property(e => e.SampleName)
                .HasMaxLength(200)
                .HasColumnName("sample_name");
            entity.Property(e => e.SampleNo)
                .HasMaxLength(100)
                .HasColumnName("sample_no");
            entity.Property(e => e.SourceSystem)
                .HasMaxLength(20)
                .HasDefaultValue("new")
                .HasColumnName("source_system");
            entity.Property(e => e.SpecimenCount).HasColumnName("specimen_count");
            entity.Property(e => e.SpecimenRadiusMm)
                .HasColumnType("decimal(9, 2)")
                .HasColumnName("specimen_radius_mm");
            entity.Property(e => e.StandardNo)
                .HasMaxLength(50)
                .HasColumnName("standard_no");
            entity.Property(e => e.Temperature).HasColumnName("temperature");
            entity.Property(e => e.TestDate).HasColumnName("test_date");
            entity.Property(e => e.TopCoefficient).HasColumnName("top_coefficient");
        });

        modelBuilder.Entity<OutboxEntry>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__outbox_e__3213E83FDC1A846F");

            entity.ToTable("outbox_entry");

            entity.HasIndex(e => e.AggregateRootId, "IX_OutboxEntry_AggregateRootId");

            entity.HasIndex(e => e.EventId, "IX_OutboxEntry_EventId").IsUnique();

            entity.HasIndex(e => new { e.Published, e.OccurredOn }, "IX_OutboxEntry_Published_OccurredOn");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("(newid())")
                .HasColumnName("id");
            entity.Property(e => e.AggregateRootId)
                .HasMaxLength(200)
                .HasColumnName("aggregate_root_id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getutcdate())")
                .HasColumnName("created_at");
            entity.Property(e => e.DeadLettered).HasColumnName("dead_lettered");
            entity.Property(e => e.Error).HasColumnName("error");
            entity.Property(e => e.EventId).HasColumnName("event_id");
            entity.Property(e => e.EventType)
                .HasMaxLength(500)
                .HasColumnName("event_type");
            entity.Property(e => e.OccurredOn).HasColumnName("occurred_on");
            entity.Property(e => e.Payload).HasColumnName("payload");
            entity.Property(e => e.Published).HasColumnName("published");
            entity.Property(e => e.PublishedAt).HasColumnName("published_at");
            entity.Property(e => e.RetryCount).HasColumnName("retry_count");
        });

        modelBuilder.Entity<ParamsturctureBuyer>(entity =>
        {
            entity.ToTable("paramsturcture_buyer");

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.BuyerId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("buyer_id");
            entity.Property(e => e.ParamStructureId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("param_structure_id");
        });

        modelBuilder.Entity<ParamsturctureStandardfamily>(entity =>
        {
            entity.ToTable("paramsturcture_standardfamily");

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.IdStandardFamily)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("id_standard_family");
            entity.Property(e => e.ParamStructureId)
                .HasMaxLength(25)
                .IsUnicode(false)
                .HasColumnName("param_structure_id");

            entity.HasOne(d => d.IdStandardFamilyNavigation).WithMany(p => p.ParamsturctureStandardfamilies)
                .HasForeignKey(d => d.IdStandardFamily)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_paramsturcture_standardfamily_basic_standard_family");

            entity.HasOne(d => d.ParamStructure).WithMany(p => p.ParamsturctureStandardfamilies)
                .HasForeignKey(d => d.ParamStructureId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_paramsturcture_standardfamily_basic_param_structure");
        });

        modelBuilder.Entity<PhysicalWeightRecord>(entity =>
        {
            entity.ToTable("physical_weight_record");

            entity.HasIndex(e => e.ReportNumber, "IX_physical_weight_record_report_number");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.Area)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("area");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("datetime")
                .HasColumnName("created_at");
            entity.Property(e => e.EnvHumidity)
                .HasColumnType("decimal(5, 2)")
                .HasColumnName("env_humidity");
            entity.Property(e => e.EnvTemperature)
                .HasColumnType("decimal(5, 2)")
                .HasColumnName("env_temperature");
            entity.Property(e => e.GPerM)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("g_per_m");
            entity.Property(e => e.GPerPiece)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("g_per_piece");
            entity.Property(e => e.GPerSqm)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("g_per_sqm");
            entity.Property(e => e.LbPerDozen)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("lb_per_dozen");
            entity.Property(e => e.LengthCm)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("length_cm");
            entity.Property(e => e.OzPerSqyd)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("oz_per_sqyd");
            entity.Property(e => e.OzPerYd)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("oz_per_yd");
            entity.Property(e => e.PieceCount).HasColumnName("piece_count");
            entity.Property(e => e.RecordIndex).HasColumnName("record_index");
            entity.Property(e => e.ReportNumber)
                .HasMaxLength(50)
                .HasColumnName("report_number");
            entity.Property(e => e.SampleId)
                .HasMaxLength(50)
                .HasColumnName("sample_id");
            entity.Property(e => e.TestPoint)
                .HasMaxLength(50)
                .HasColumnName("test_point");
            entity.Property(e => e.TestTime)
                .HasColumnType("datetime")
                .HasColumnName("test_time");
            entity.Property(e => e.TestType)
                .HasMaxLength(20)
                .HasColumnName("test_type");
            entity.Property(e => e.Weight)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("weight");
        });

        modelBuilder.Entity<SysUser>(entity =>
        {
            entity.HasKey(e => e.UserId);

            entity.ToTable("sys_user");

            entity.HasIndex(e => e.UserName, "UX_sys_user_user_name").IsUnique();

            entity.Property(e => e.UserId)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("user_id");
            entity.Property(e => e.CreateTime)
                .HasColumnType("datetime")
                .HasColumnName("create_time");
            entity.Property(e => e.EmployeeId)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("employee_id");
            entity.Property(e => e.LastLoginIp)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("last_login_ip");
            entity.Property(e => e.LoginFailCount).HasColumnName("login_fail_count");
            entity.Property(e => e.MustChangePassword).HasColumnName("must_change_password");
            entity.Property(e => e.NickName)
                .HasMaxLength(50)
                .HasColumnName("nick_name");
            entity.Property(e => e.PassWord)
                .HasMaxLength(500)
                .IsUnicode(false)
                .HasColumnName("pass_word");
            entity.Property(e => e.PasswordResetAt)
                .HasPrecision(0)
                .HasColumnName("password_reset_at");
            entity.Property(e => e.ResetBy)
                .HasMaxLength(64)
                .HasColumnName("reset_by");
            entity.Property(e => e.ResetReason)
                .HasMaxLength(256)
                .HasColumnName("reset_reason");
            entity.Property(e => e.Role)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasDefaultValue("Visitor")
                .HasColumnName("role");
            entity.Property(e => e.Status)
                .HasDefaultValue((byte)1)
                .HasColumnName("status");
            entity.Property(e => e.UpdatedTime)
                .HasColumnType("datetime")
                .HasColumnName("updated_time");
            entity.Property(e => e.UserName)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("user_name");
        });

        modelBuilder.Entity<Template>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("pk_templates");

            entity.ToTable("templates");

            entity.HasIndex(e => new { e.Site, e.BusinessCategory }, "ix_templates_site_business_category");

            entity.HasIndex(e => e.Status, "ix_templates_status");

            entity.Property(e => e.Id)
                .HasMaxLength(64)
                .HasColumnName("id");
            entity.Property(e => e.BusinessCategory)
                .HasMaxLength(128)
                .HasColumnName("business_category");
            entity.Property(e => e.CalculationMode)
                .HasMaxLength(64)
                .HasColumnName("calculation_mode");
            entity.Property(e => e.FileType).HasColumnName("file_type");
            entity.Property(e => e.Site).HasColumnName("site");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.TemplateIndex).HasColumnName("template_index");
            entity.Property(e => e.TemplateName)
                .HasMaxLength(256)
                .HasColumnName("template_name");
            entity.Property(e => e.TemplateUrl)
                .HasMaxLength(512)
                .HasColumnName("template_url");
            entity.Property(e => e.UpdateAt).HasColumnName("update_at");
            entity.Property(e => e.Version)
                .HasDefaultValue(1)
                .HasColumnName("version");
        });

        modelBuilder.Entity<TemplateStructure>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("pk_template_structures");

            entity.ToTable("template_structures");

            entity.HasIndex(e => e.TemplateId, "ix_template_structures_template_id");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.AfterWashDataCount).HasColumnName("after_wash_data_count");
            entity.Property(e => e.SampleDataAreaCount).HasColumnName("sample_data_area_count");
            entity.Property(e => e.SampleResultAreaCount).HasColumnName("sample_result_area_count");
            entity.Property(e => e.TemplateId)
                .HasMaxLength(64)
                .HasColumnName("template_id");
            entity.Property(e => e.TestConditionCount).HasColumnName("test_condition_count");
            entity.Property(e => e.TestMethodCount).HasColumnName("test_method_count");

            entity.HasOne(d => d.Template).WithMany(p => p.TemplateStructures)
                .HasForeignKey(d => d.TemplateId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_template_structures_templates");
        });

        modelBuilder.Entity<TestConditionTextTemplate>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("pk_test_condition_text_templates");

            entity.ToTable("test_condition_text_templates");

            entity.HasIndex(e => e.TemplateId, "ix_test_condition_text_templates_template_id");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.TemplateId)
                .HasMaxLength(64)
                .HasColumnName("template_id");
            entity.Property(e => e.TemplateIndex).HasColumnName("template_index");
            entity.Property(e => e.Text).HasColumnName("text");

            entity.HasOne(d => d.Template).WithMany(p => p.TestConditionTextTemplates)
                .HasForeignKey(d => d.TemplateId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_test_condition_text_templates_templates");
        });

        modelBuilder.Entity<StandardPdfVersion>(entity =>
        {
            entity.ToTable("standard_pdf_version");

            entity.HasKey(e => e.Id).HasName("PK_standard_pdf_version");

            entity.HasIndex(e => new { e.StandardCode, e.VersionNo }, "UX_standard_pdf_version_standard_version")
                .IsUnique();

            entity.HasIndex(e => e.StandardCode, "IX_standard_pdf_version_standard_code");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.StandardCode)
                .HasMaxLength(100)
                .HasColumnName("standard_code");
            entity.Property(e => e.Remark)
                .HasMaxLength(500)
                .HasColumnName("remark");
            entity.Property(e => e.VersionNo)
                .HasMaxLength(50)
                .HasColumnName("version_no");
            entity.Property(e => e.FileName)
                .HasMaxLength(260)
                .HasColumnName("file_name");
            entity.Property(e => e.StoragePath)
                .HasMaxLength(500)
                .HasColumnName("storage_path");
            entity.Property(e => e.FileSize).HasColumnName("file_size");
            entity.Property(e => e.ClauseNumbers).HasColumnName("clause_numbers");
            entity.Property(e => e.UploadedBy)
                .HasMaxLength(100)
                .HasColumnName("uploaded_by");
            entity.Property(e => e.UploadedAt)
                .HasColumnType("datetime2")
                .HasColumnName("uploaded_at");
            entity.Property(e => e.EditedBy)
                .HasMaxLength(100)
                .HasColumnName("edited_by");
            entity.Property(e => e.EditedAt)
                .HasColumnType("datetime2")
                .HasColumnName("edited_at");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("datetime2")
                .HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("datetime2")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<StandardPdfClause>(entity =>
        {
            entity.ToTable("standard_pdf_clause");
            entity.HasKey(e => e.Id).HasName("PK_standard_pdf_clause");
            entity.HasIndex(e => new { e.VersionId, e.ClauseNo }, "UX_standard_pdf_clause_version_no").IsUnique();
            entity.HasIndex(e => e.VersionId, "IX_standard_pdf_clause_version_id");
            entity.Property(e => e.Id).ValueGeneratedNever().HasColumnName("id");
            entity.Property(e => e.VersionId).HasColumnName("version_id");
            entity.Property(e => e.ClauseNo).HasMaxLength(50).HasColumnName("clause_no");
            entity.Property(e => e.Title).HasMaxLength(300).HasColumnName("title");
            entity.Property(e => e.PageNo).HasColumnName("page_no");
            entity.Property(e => e.Level).HasColumnName("level");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.CreatedAt).HasColumnType("datetime2").HasColumnName("created_at");
        });

        modelBuilder.Entity<StandardPdfClauseCase>(entity =>
        {
            entity.ToTable("standard_pdf_clause_case");
            entity.HasKey(e => e.Id).HasName("PK_standard_pdf_clause_case");
            entity.HasIndex(e => e.ClauseId, "IX_standard_pdf_clause_case_clause_id");
            entity.Property(e => e.Id).ValueGeneratedNever().HasColumnName("id");
            entity.Property(e => e.ClauseId).HasColumnName("clause_id");
            entity.Property(e => e.CaseTitle).HasMaxLength(200).HasColumnName("case_title");
            entity.Property(e => e.CaseReference).HasMaxLength(100).HasColumnName("case_reference");
            entity.Property(e => e.CaseUrl).HasMaxLength(500).HasColumnName("case_url");
            entity.Property(e => e.Summary).HasMaxLength(1000).HasColumnName("summary");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.CreatedAt).HasColumnType("datetime2").HasColumnName("created_at");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
