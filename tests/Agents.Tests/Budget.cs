using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

public sealed record Budget(AmountCollection Amounts) : IQuery<Result<int, ApiError>>;
