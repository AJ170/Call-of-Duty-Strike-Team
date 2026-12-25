using System.Runtime.InteropServices;
using UnityEngine;

public class GameCenterBinding
{
	// "__Internal" exists only on iOS. IL2CPP resolves "__Internal" imports when it links the player, so on any
	// other IL2CPP platform (PS Vita) the build fails with undefined symbols. A named library is looked up only when
	// a call is made, and every call here is behind an iPhone check.
#if UNITY_IPHONE
	private const string NativeLibrary = "__Internal";
#else
	private const string NativeLibrary = "prime31_ios_only";
#endif

	[DllImport(NativeLibrary)]
	private static extern bool _gameCenterIsGameCenterAvailable();

	public static bool isGameCenterAvailable()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			return _gameCenterIsGameCenterAvailable();
		}
		return false;
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterAuthenticateLocalPlayer();

	public static void authenticateLocalPlayer()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterAuthenticateLocalPlayer();
		}
	}

	[DllImport(NativeLibrary)]
	private static extern bool _gameCenterIsPlayerAuthenticated();

	public static bool isPlayerAuthenticated()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			return _gameCenterIsPlayerAuthenticated();
		}
		return false;
	}

	[DllImport(NativeLibrary)]
	private static extern string _gameCenterPlayerAlias();

	public static string playerAlias()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			return _gameCenterPlayerAlias();
		}
		return string.Empty;
	}

	[DllImport(NativeLibrary)]
	private static extern string _gameCenterPlayerIdentifier();

	public static string playerIdentifier()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			return _gameCenterPlayerIdentifier();
		}
		return string.Empty;
	}

	[DllImport(NativeLibrary)]
	private static extern bool _gameCenterIsUnderage();

	public static bool isUnderage()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			return _gameCenterIsUnderage();
		}
		return false;
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterRetrieveFriends(bool loadProfileImages);

	public static void retrieveFriends(bool loadProfileImages)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterRetrieveFriends(loadProfileImages);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterLoadPlayerData(string playerIds, bool loadProfileImages);

	public static void loadPlayerData(string[] playerIdArray, bool loadProfileImages)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterLoadPlayerData(string.Join(",", playerIdArray), loadProfileImages);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterLoadProfilePhotoForLocalPlayer();

	public static void loadProfilePhotoForLocalPlayer()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterLoadProfilePhotoForLocalPlayer();
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterLoadLeaderboardLeaderboardTitles();

	public static void loadLeaderboardTitles()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterLoadLeaderboardLeaderboardTitles();
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterReportScore(long score, string leaderboardId);

	public static void reportScore(long score, string leaderboardId)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterReportScore(score, leaderboardId);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterShowLeaderboardWithTimeScope(int timeScope);

	public static void showLeaderboardWithTimeScope(GameCenterLeaderboardTimeScope timeScope)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterShowLeaderboardWithTimeScope((int)timeScope);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterShowLeaderboardWithTimeScopeAndLeaderboardId(int timeScope, string leaderboardId);

	public static void showLeaderboardWithTimeScopeAndLeaderboard(GameCenterLeaderboardTimeScope timeScope, string leaderboardId)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterShowLeaderboardWithTimeScopeAndLeaderboardId((int)timeScope, leaderboardId);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterRetrieveScores(bool friendsOnly, int timeScope, int start, int end);

	public static void retrieveScores(bool friendsOnly, GameCenterLeaderboardTimeScope timeScope, int start, int end)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterRetrieveScores(friendsOnly, (int)timeScope, start, end);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterRetrieveScoresForLeaderboard(bool friendsOnly, int timeScope, int start, int end, string leaderboardId);

	public static void retrieveScores(bool friendsOnly, GameCenterLeaderboardTimeScope timeScope, int start, int end, string leaderboardId)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterRetrieveScoresForLeaderboard(friendsOnly, (int)timeScope, start, end, leaderboardId);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterRetrieveScoresForPlayerId(string playerId);

	public static void retrieveScoresForPlayerId(string playerId)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterRetrieveScoresForPlayerId(playerId);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterRetrieveScoresForPlayerIdAndLeaderboard(string playerId, string leaderboardId);

	public static void retrieveScoresForPlayerId(string playerId, string leaderboardId)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterRetrieveScoresForPlayerIdAndLeaderboard(playerId, leaderboardId);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterRetrieveScoresForPlayerIdAndLeaderboardScope(string playerId, string leaderboardId, bool allTime, bool friendsOnly);

	public static void retrieveScoresForPlayerId(string playerId, string leaderboardId, bool allTime, bool friendsOnly)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterRetrieveScoresForPlayerIdAndLeaderboardScope(playerId, leaderboardId, allTime, friendsOnly);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterReportAchievement(string identifier, float percent);

	public static void reportAchievement(string identifier, float percent)
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterReportAchievement(identifier, percent);
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterGetAchievements();

	public static void getAchievements()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterGetAchievements();
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterResetAchievements();

	public static void resetAchievements()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterResetAchievements();
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterShowAchievements();

	public static void showAchievements()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterShowAchievements();
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterRetrieveAchievementMetadata();

	public static void retrieveAchievementMetadata()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterRetrieveAchievementMetadata();
		}
	}

	[DllImport(NativeLibrary)]
	private static extern void _gameCenterShowCompletionBannerForAchievements();

	public static void showCompletionBannerForAchievements()
	{
		if (Application.platform == RuntimePlatform.IPhonePlayer)
		{
			_gameCenterShowCompletionBannerForAchievements();
		}
	}
}
