﻿using sergiye.Common;
using System;
using System.Collections.Generic;
using System.DirectoryServices.AccountManagement;
using System.Linq;
using System.Security.Principal;

namespace rdpWrapper {

  internal class LocalUsersManager: IDisposable {

    private readonly Logger logger;
    private readonly PrincipalContext context;

    public const string RemoteDesktopUsersGroupSid = "S-1-5-32-555";

    public LocalUsersManager(Logger logger) {
      this.logger = logger;
      context = new PrincipalContext(ContextType.Machine);
    }

    public UserPrincipal FindUser(string userName) {
      if (userName.IsNullOrEmpty())
        throw new ArgumentException("用户名不能为空。");

      return UserPrincipal.FindByIdentity(context, userName);
    }

    public UserPrincipal CreateUser(string userName, string password) {
      if (userName.IsNullOrEmpty())
        throw new ArgumentException("用户名不能为空。");
      if (password.IsNullOrEmpty())
        throw new ArgumentNullException(nameof(password));

      var user = new UserPrincipal(context) {
        Name = userName,
        PasswordNeverExpires = true,
        UserCannotChangePassword = false,
        Enabled = true,
      };
      user.SetPassword(password);
      user.Save();
      logger.Log($"已创建用户“{userName}”。", Logger.StateKind.Info);
      return user;
    }

    public void EnsureUserInRemoteDesktopUsers(UserPrincipal user) {

      if (user == null)
        throw new ArgumentNullException(nameof(user));

      var group = GetRemoteDesktopUserGroup();
      if (!group.Members.Contains(user)) {
        group.Members.Add(user);
        group.Save();
        logger.Log($"已将用户“{user.Name}”添加到“{group.Name}”组。", Logger.StateKind.Info);
      }
      else {
        logger.Log($"用户“{user.Name}”已经是“{group.Name}”的成员。", Logger.StateKind.Info);
      }
    }

    public IEnumerable<string> GetRemoteDesktopUsers() {

      var group = GetRemoteDesktopUserGroup();
      return group.Members.Select(u => u.Name);
    }

    public GroupPrincipal GetRemoteDesktopUserGroup() {
      var remoteDesktopGroupSid = new SecurityIdentifier(RemoteDesktopUsersGroupSid);
      return GroupPrincipal.FindByIdentity(context, IdentityType.Sid, remoteDesktopGroupSid.Value)
        ?? throw new Exception($"未在本机找到“Remote Desktop Users”组。");
    }

    public void Dispose() {
      context?.Dispose();
    }
  }
}
