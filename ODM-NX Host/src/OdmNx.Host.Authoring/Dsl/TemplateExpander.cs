using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Authoring.Dsl;

internal sealed record TemplateReferenceNode(string Name, int Line, int Column) : ConditionNode;

internal static class TemplateExpander
{
    public static ConditionNode Expand(
        ConditionNode node,
        IReadOnlyDictionary<string, ConditionNode> templates,
        HashSet<string> expansionStack)
    {
        if (node is TemplateReferenceNode reference)
        {
            if (!templates.TryGetValue(reference.Name, out var body))
            {
                throw new AuthoringDslException(
                    Contracts.RuleAuthoringDiagnosticCodes.MacroNotFound,
                    $"Template '{reference.Name}' was not found.",
                    reference.Line,
                    reference.Column);
            }

            if (!expansionStack.Add(reference.Name))
            {
                throw new AuthoringDslException(
                    Contracts.RuleAuthoringDiagnosticCodes.MacroExpansionError,
                    $"Template expansion cycle detected at '{reference.Name}'.",
                    reference.Line,
                    reference.Column);
            }

            try
            {
                return Expand(body, templates, expansionStack);
            }
            finally
            {
                expansionStack.Remove(reference.Name);
            }
        }

        return node switch
        {
            AndNode and => new AndNode(and.Children.Select(child => Expand(child, templates, expansionStack)).ToArray()),
            OrNode or => new OrNode(or.Children.Select(child => Expand(child, templates, expansionStack)).ToArray()),
            NotNode not => new NotNode(Expand(not.Child, templates, expansionStack)),
            ComparisonNode comparison => new ComparisonNode(
                ExpandValue(comparison.Left, templates, expansionStack),
                comparison.Operator,
                ExpandValue(comparison.Right, templates, expansionStack))
            {
                Tolerance = comparison.Tolerance,
                CaseSensitive = comparison.CaseSensitive
            },
            InNode @in => new InNode(
                ExpandValue(@in.Value, templates, expansionStack),
                @in.Values.Select(value => ExpandValue(value, templates, expansionStack)).ToArray()),
            ExistsNode exists => new ExistsNode(ExpandValue(exists.Value, templates, expansionStack)),
            IsMissingNode isMissing => new IsMissingNode(ExpandValue(isMissing.Value, templates, expansionStack)),
            IsNullNode isNull => new IsNullNode(ExpandValue(isNull.Value, templates, expansionStack)),
            IsEmptyNode isEmpty => new IsEmptyNode(ExpandValue(isEmpty.Value, templates, expansionStack)),
            AnyNode any => new AnyNode(
                ExpandValue(any.Collection, templates, expansionStack),
                any.ItemVariable,
                Expand(any.Predicate, templates, expansionStack)),
            AllNode all => new AllNode(
                ExpandValue(all.Collection, templates, expansionStack),
                all.ItemVariable,
                Expand(all.Predicate, templates, expansionStack)),
            BetweenNode between => new BetweenNode(
                ExpandValue(between.Value, templates, expansionStack),
                ExpandValue(between.Lower, templates, expansionStack),
                ExpandValue(between.Upper, templates, expansionStack),
                between.IncludeLower,
                between.IncludeUpper),
            LetNode let => new LetNode(
                let.Name,
                ExpandValue(let.Value, templates, expansionStack),
                Expand(let.Body, templates, expansionStack)),
            _ => node
        };
    }

    private static ValueExpression ExpandValue(
        ValueExpression expression,
        IReadOnlyDictionary<string, ConditionNode> templates,
        HashSet<string> expansionStack)
    {
        return expression switch
        {
            FunctionExpression function => new FunctionExpression(
                function.Name,
                function.Arguments.Select(argument => ExpandValue(argument, templates, expansionStack)).ToArray()),
            ArithmeticExpression arithmetic => new ArithmeticExpression(
                arithmetic.Operator,
                ExpandValue(arithmetic.Left, templates, expansionStack),
                ExpandValue(arithmetic.Right, templates, expansionStack)),
            UnaryExpression unary => new UnaryExpression(
                unary.Operator,
                ExpandValue(unary.Operand, templates, expansionStack)),
            CountExpression count => new CountExpression(
                ExpandValue(count.Collection, templates, expansionStack),
                count.ItemVariable,
                count.Predicate is null ? null : Expand(count.Predicate, templates, expansionStack)),
            IfExpression ifExpression => new IfExpression(
                Expand(ifExpression.Condition, templates, expansionStack),
                ExpandValue(ifExpression.Then, templates, expansionStack),
                ExpandValue(ifExpression.Else, templates, expansionStack)),
            LetExpression let => new LetExpression(
                let.Name,
                ExpandValue(let.Value, templates, expansionStack),
                ExpandValue(let.Body, templates, expansionStack)),
            IndexExpression index => new IndexExpression(
                ExpandValue(index.Collection, templates, expansionStack),
                ExpandValue(index.Index, templates, expansionStack)),
            ListExpression list => new ListExpression(
                list.Items.Select(item => ExpandValue(item, templates, expansionStack)).ToArray()),
            MapExpression map => new MapExpression(
                ExpandValue(map.Collection, templates, expansionStack),
                map.ItemVariable,
                ExpandValue(map.Body, templates, expansionStack)),
            FilterExpression filter => new FilterExpression(
                ExpandValue(filter.Collection, templates, expansionStack),
                filter.ItemVariable,
                Expand(filter.Predicate, templates, expansionStack)),
            SwitchExpression switchExpression => new SwitchExpression(
                ExpandValue(switchExpression.Discriminant, templates, expansionStack),
                switchExpression.Cases
                    .Select(item => new SwitchCase(
                        ExpandValue(item.When, templates, expansionStack),
                        ExpandValue(item.Then, templates, expansionStack)))
                    .ToArray(),
                switchExpression.Default is null
                    ? null
                    : ExpandValue(switchExpression.Default, templates, expansionStack)),
            _ => expression
        };
    }
}
