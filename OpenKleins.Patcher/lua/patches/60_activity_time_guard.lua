-- Guard activity-time lookups that may run before asynchronous data arrives.
local K = rawget(_G, "OpenKleins")
if type(K) ~= "table" or type(K.registerPatch) ~= "function" then
    return "common not ready"
end

return K.registerPatch({
    id = "activity_time_guard",
    marker = "__openkleins_activity_time_patch",
    apply = function(self)
        local activity = self:require("logic/activity_time/logic_activity_time", "logic_activity_time")
        if type(activity) ~= "table" then
            return "not ready"
        end

        self:guard(activity, "GetActivityTimInfo")
        self:guard(activity, "GetLimitActivityTimInfo")
        self:guard(activity, "GetCurTurnLimitActivityTimInfo")
        self:guard(activity, "IsInLimitActivityTime")
        self:guard(activity, "IsInBattlePassTime")

        return "applied"
    end
})

