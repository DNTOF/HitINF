// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using Xunit;

// Hitbox11Localization / Hitbox11Log / HitInfApi 均为进程级静态状态，禁用并行避免用例间语言或日志状态串扰。
[assembly: CollectionBehavior(DisableTestParallelization = true)]
