using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace TrueBase.Core.Data
{
    /// <summary>길드 목록을 고르는 순서.</summary>
    public enum GuildOrder
    {
        /// <summary>최근에 만든 길드부터.</summary>
        Latest,

        /// <summary>부를 때마다 무작위.</summary>
        Random
    }

    /// <summary>길드 하나의 정보.</summary>
    public sealed class GuildInfo
    {
        /// <summary>길드 ID.</summary>
        [JsonProperty("id")]
        public string Id { get; set; }

        /// <summary>길드가 속한 그룹. 게임이 만들 때 정한 글자(언어·서버 등)입니다.</summary>
        [JsonProperty("group")]
        public string Group { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        /// <summary>길드장의 계정 ID.</summary>
        [JsonProperty("leader_account_id")]
        public string LeaderAccountId { get; set; }

        [JsonProperty("leader_name")]
        public string LeaderName { get; set; }

        /// <summary>현재 인원.</summary>
        [JsonProperty("member_count")]
        public int MemberCount { get; set; }

        /// <summary>최대 인원.</summary>
        [JsonProperty("max_members")]
        public int MaxMembers { get; set; }

        /// <summary>true면 신청하는 즉시 가입됩니다. false면 길드장이 승인합니다.</summary>
        [JsonProperty("auto_join")]
        public bool AutoJoin { get; set; }

        /// <summary>게임이 넣은 길드 추가 데이터.</summary>
        [JsonProperty("data")]
        public string Data { get; set; }

        [JsonProperty("created_at")]
        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>길드원 한 명.</summary>
    public sealed class GuildMember
    {
        /// <summary>계정 ID.</summary>
        [JsonProperty("account_id")]
        public string AccountId { get; set; }

        [JsonProperty("display_name")]
        public string Name { get; set; }

        /// <summary>등급. 길드장은 <c>leader</c>, 일반 길드원은 <c>member</c>.</summary>
        [JsonProperty("grade")]
        public string Grade { get; set; }

        /// <summary>길드장인지 여부.</summary>
        public bool IsLeader => Grade == "leader";

        /// <summary>마지막 접속 시각. 기록이 없으면 null.</summary>
        [JsonProperty("last_seen_at")]
        public DateTimeOffset? LastSeenAt { get; set; }

        [JsonProperty("joined_at")]
        public DateTimeOffset JoinedAt { get; set; }

        /// <summary>게임이 넣은 길드원 추가 데이터.</summary>
        [JsonProperty("data")]
        public string Data { get; set; }
    }

    /// <summary>길드 정보와 길드원 목록.</summary>
    public sealed class GuildDetail
    {
        [JsonProperty("guild")]
        public GuildInfo Guild { get; set; }

        /// <summary>길드원 목록. 길드장이 맨 앞이고 나머지는 가입한 순서입니다.</summary>
        [JsonProperty("members")]
        public IReadOnlyList<GuildMember> Members { get; set; } = Array.Empty<GuildMember>();

        /// <summary>이 길드에서의 내 정보. 내가 가입하지 않은 길드면 null.</summary>
        [JsonProperty("me")]
        public GuildMember Me { get; set; }
    }

    /// <summary>길드 가입 요청의 결과.</summary>
    public sealed class GuildJoinOutcome
    {
        /// <summary>true면 바로 가입됐고, false면 신청이 등록돼 길드장의 승인을 기다립니다.</summary>
        [JsonProperty("joined")]
        public bool Joined { get; set; }
    }

    /// <summary>내가 넣은 가입 신청 하나.</summary>
    public sealed class MyGuildRequest
    {
        [JsonProperty("guild")]
        public GuildInfo Guild { get; set; }

        [JsonProperty("created_at")]
        public DateTimeOffset RequestedAt { get; set; }

        /// <summary>신청할 때 함께 보낸 길드원 추가 데이터.</summary>
        [JsonProperty("data")]
        public string Data { get; set; }
    }

    /// <summary>우리 길드에 가입을 신청한 플레이어.</summary>
    public sealed class GuildApplicant
    {
        /// <summary>계정 ID.</summary>
        [JsonProperty("account_id")]
        public string AccountId { get; set; }

        [JsonProperty("display_name")]
        public string Name { get; set; }

        /// <summary>마지막 접속 시각. 기록이 없으면 null.</summary>
        [JsonProperty("last_seen_at")]
        public DateTimeOffset? LastSeenAt { get; set; }

        [JsonProperty("created_at")]
        public DateTimeOffset RequestedAt { get; set; }

        /// <summary>신청할 때 함께 보낸 길드원 추가 데이터.</summary>
        [JsonProperty("data")]
        public string Data { get; set; }
    }
}
