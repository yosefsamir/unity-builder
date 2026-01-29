namespace CreatorSDK.Editor
{
    /// <summary>
    /// Lua script templates for different object types
    /// </summary>
    public static class LuaTemplates
    {
        public static string GetDefaultTemplate(string objectName)
        {
            return $@"-- Lua Script for: {objectName}
-- This script runs inside the Scenario Runtime environment

-- ============================================
-- LIFECYCLE FUNCTIONS
-- ============================================

-- Called when the object is first spawned
function OnStart()
    self:Log(""Object initialized: {objectName}"")
end

-- Called every frame (deltaTime is time since last frame)
function OnUpdate(deltaTime)
    -- Example: Slowly rotate the object
    -- self:Rotate(0, 30 * deltaTime, 0)
end

-- ============================================
-- INTERACTION FUNCTIONS
-- ============================================

-- Called when a user interacts with this object
function OnInteract(userId)
    self:Log(""User "" .. userId .. "" interacted with this object"")
    
    -- Example: Toggle visibility
    -- local visible = self:GetProperty(""visible"")
    -- self:SetProperty(""visible"", not visible)
end

-- Called when another object enters this object's trigger zone
function OnTriggerEnter(other)
    self:Log(""Object entered trigger: "" .. other.name)
end

-- Called when another object exits this object's trigger zone
function OnTriggerExit(other)
    self:Log(""Object exited trigger: "" .. other.name)
end

-- ============================================
-- PROPERTY FUNCTIONS
-- ============================================

-- Called when a property is changed by the user or system
function OnPropertyChanged(propertyName, newValue)
    self:Log(""Property changed: "" .. propertyName .. "" = "" .. tostring(newValue))
end

-- ============================================
-- CUSTOM FUNCTIONS
-- ============================================

-- Add your custom functions below
-- You can call them from other functions using: MyCustomFunction()

function MyCustomFunction()
    -- Your code here
end
";
        }

        public static string GetInteractableTemplate(string objectName)
        {
            return $@"-- Interactive Object: {objectName}
-- Responds to user interactions

local isActive = false
local originalColor = {{r = 1, g = 1, b = 1, a = 1}}
local activeColor = {{r = 0, g = 1, b = 0, a = 1}}

function OnStart()
    self:Log(""{objectName} ready for interaction"")
end

function OnInteract(userId)
    isActive = not isActive
    
    if isActive then
        self:SetColor(activeColor.r, activeColor.g, activeColor.b, activeColor.a)
        self:Log(""Activated by user: "" .. userId)
        OnActivated()
    else
        self:SetColor(originalColor.r, originalColor.g, originalColor.b, originalColor.a)
        self:Log(""Deactivated by user: "" .. userId)
        OnDeactivated()
    end
end

function OnActivated()
    -- Add custom activation behavior here
    -- Example: Start an animation
    -- self:PlayAnimation(""Activate"")
end

function OnDeactivated()
    -- Add custom deactivation behavior here
    -- Example: Stop animation
    -- self:PlayAnimation(""Idle"")
end
";
        }

        public static string GetRotatingTemplate(string objectName)
        {
            return $@"-- Rotating Object: {objectName}
-- Continuously rotates around an axis

local rotationSpeed = 45  -- degrees per second
local axisX = 0
local axisY = 1  -- Rotate around Y axis
local axisZ = 0
local isRotating = true

function OnStart()
    self:Log(""{objectName} starting rotation"")
end

function OnUpdate(deltaTime)
    if isRotating then
        self:Rotate(
            axisX * rotationSpeed * deltaTime,
            axisY * rotationSpeed * deltaTime,
            axisZ * rotationSpeed * deltaTime
        )
    end
end

function OnInteract(userId)
    isRotating = not isRotating
    
    if isRotating then
        self:Log(""Rotation started"")
    else
        self:Log(""Rotation stopped"")
    end
end

function OnPropertyChanged(name, value)
    if name == ""rotationSpeed"" then
        rotationSpeed = value
    end
end
";
        }

        public static string GetTriggerZoneTemplate(string objectName)
        {
            return $@"-- Trigger Zone: {objectName}
-- Detects when objects enter or exit

local objectsInside = {{}}
local maxObjects = 5

function OnStart()
    self:Log(""{objectName} trigger zone active"")
end

function OnTriggerEnter(other)
    if #objectsInside < maxObjects then
        table.insert(objectsInside, other.name)
        self:Log(""Entered: "" .. other.name .. "" (Total: "" .. #objectsInside .. "")"")
        
        OnObjectEntered(other)
    else
        self:Log(""Zone full! Cannot accept: "" .. other.name)
    end
end

function OnTriggerExit(other)
    for i, name in ipairs(objectsInside) do
        if name == other.name then
            table.remove(objectsInside, i)
            break
        end
    end
    
    self:Log(""Exited: "" .. other.name .. "" (Remaining: "" .. #objectsInside .. "")"")
    
    OnObjectExited(other)
end

function OnObjectEntered(other)
    -- Custom enter logic
    -- Example: Change color based on count
    local intensity = #objectsInside / maxObjects
    self:SetColor(intensity, 1 - intensity, 0, 0.5)
end

function OnObjectExited(other)
    -- Custom exit logic
    if #objectsInside == 0 then
        self:SetColor(0, 1, 0, 0.5)  -- Reset to green when empty
    end
end
";
        }

        public static string GetAnimatedTemplate(string objectName)
        {
            return $@"-- Animated Object: {objectName}
-- Controls animations based on state

local currentState = ""idle""
local states = {{""idle"", ""active"", ""special""}}

function OnStart()
    self:PlayAnimation(""Idle"")
    self:Log(""{objectName} animation controller ready"")
end

function OnInteract(userId)
    -- Cycle through states
    local currentIndex = 1
    for i, state in ipairs(states) do
        if state == currentState then
            currentIndex = i
            break
        end
    end
    
    currentIndex = currentIndex + 1
    if currentIndex > #states then
        currentIndex = 1
    end
    
    currentState = states[currentIndex]
    
    -- Play corresponding animation
    if currentState == ""idle"" then
        self:PlayAnimation(""Idle"")
    elseif currentState == ""active"" then
        self:PlayAnimation(""Active"")
    elseif currentState == ""special"" then
        self:PlayAnimation(""Special"")
    end
    
    self:Log(""State changed to: "" .. currentState)
end

function OnPropertyChanged(name, value)
    if name == ""animationState"" then
        currentState = value
        self:PlayAnimation(value)
    end
end
";
        }

        public static string GetMovingPlatformTemplate(string objectName)
        {
            return $@"-- Moving Platform: {objectName}
-- Moves between waypoints

local waypoints = {{
    {{x = 0, y = 0, z = 0}},
    {{x = 5, y = 0, z = 0}},
    {{x = 5, y = 3, z = 0}},
    {{x = 0, y = 3, z = 0}}
}}

local currentWaypoint = 1
local moveSpeed = 2
local isMoving = true
local tolerance = 0.1

function OnStart()
    -- Store initial position as first waypoint
    local pos = self:GetPosition()
    waypoints[1] = {{x = pos.x, y = pos.y, z = pos.z}}
    
    self:Log(""{objectName} platform ready with "" .. #waypoints .. "" waypoints"")
end

function OnUpdate(deltaTime)
    if not isMoving then return end
    
    local target = waypoints[currentWaypoint]
    local pos = self:GetPosition()
    
    -- Calculate direction
    local dx = target.x - pos.x
    local dy = target.y - pos.y
    local dz = target.z - pos.z
    local distance = math.sqrt(dx*dx + dy*dy + dz*dz)
    
    if distance < tolerance then
        -- Reached waypoint, move to next
        currentWaypoint = currentWaypoint + 1
        if currentWaypoint > #waypoints then
            currentWaypoint = 1
        end
    else
        -- Move towards target
        local step = moveSpeed * deltaTime
        local ratio = step / distance
        if ratio > 1 then ratio = 1 end
        
        self:SetPosition(
            pos.x + dx * ratio,
            pos.y + dy * ratio,
            pos.z + dz * ratio
        )
    end
end

function OnInteract(userId)
    isMoving = not isMoving
    self:Log(""Platform "" .. (isMoving and ""started"" or ""stopped""))
end
";
        }
    }
}
